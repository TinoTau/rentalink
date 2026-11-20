"""用视觉模型看一张车内全景，回答：在车里哪个位置、前挡风在哪个方向、有没有人或手挡住、是否模糊、是否水平。

调用方：media-service 的漫游流水线（app/pano/tour.py）。每张图只问一次，结果缓存在每个上传的 ai_results.json，重跑不重复收费。

配置（环境变量，或写在仓库根目录的 .env 里，.env 不提交 git）：
  RENTALINK_AI_PROVIDER   anthropic（默认）、openai，或 replay（测试用：从 RENTALINK_AI_REPLAY 指向的 JSON 文件读答案，不调用接口）
  ANTHROPIC_API_KEY       用 anthropic 时必填
  RENTALINK_ANTHROPIC_MODEL  默认 claude-haiku-5-5（便宜档）
  OPENAI_API_KEY          用 openai 时必填
  RENTALINK_OPENAI_MODEL  用 openai 时必填，填 OpenAI 当前便宜档的视觉模型名
"""
import base64
import io
import json
import os
import re
import urllib.request
from pathlib import Path

from PIL import Image, ImageDraw

ZONES = ('front_seats', 'second_row', 'third_row', 'boot', 'outside', 'unclear')

PROMPT = """This is an equirectangular 360° photo taken inside a car (a right-hand-drive Toyota people mover in New Zealand).
Red vertical lines are labelled with yaw angles in degrees (-180 to 180). The image is already levelled: roof at the top, floor at the bottom.

Answer with ONLY a JSON object, no other text:
{
  "zone": one of "front_seats", "second_row", "third_row", "boot", "outside", "unclear" — where the camera is,
  "windscreen_yaw": the yaw angle (number, -180..180) at the centre of the front windscreen, or null if you cannot see it,
  "person_or_hand": "none", "small" or "large" — how much of the view a person or hand blocks,
  "blurry": true or false,
  "looks_level": true if the roof is at the top and door frames / pillars look vertical, false if the view is clearly tilted,
  "notes": a short phrase
}"""


def load_env():
    env = Path(__file__).resolve().parents[3] / '.env'  # 仓库根目录
    if env.exists():
        for line in env.read_text(encoding='utf-8').splitlines():
            if '=' in line and not line.lstrip().startswith('#'):
                k, v = line.split('=', 1)
                os.environ.setdefault(k.strip(), v.strip().strip('"'))


def tick_image(equirect_rgb, width=1536):
    """缩小并画上方位角刻度，模型据此报角度。返回 JPEG 字节。"""
    im = Image.fromarray(equirect_rgb).resize((width, width // 2))
    d = ImageDraw.Draw(im)
    for yaw in range(-180, 181, 30):
        x = (yaw + 180) / 360 * width
        d.line((x, 0, x, width // 2), fill=(255, 0, 0), width=2)
        d.rectangle((x + 2, 4, x + 46, 26), fill=(0, 0, 0))
        d.text((x + 6, 8), str(yaw), fill=(255, 255, 0))
    buf = io.BytesIO()
    im.save(buf, 'JPEG', quality=85)
    return buf.getvalue()


def _post(url, headers, body):
    req = urllib.request.Request(url, data=json.dumps(body).encode(), headers={**headers, 'content-type': 'application/json'})
    with urllib.request.urlopen(req, timeout=120) as r:
        return json.loads(r.read())


def _ask_anthropic(jpeg):
    key = os.environ.get('ANTHROPIC_API_KEY')
    if not key:
        raise RuntimeError('没有设置 ANTHROPIC_API_KEY')
    model = os.environ.get('RENTALINK_ANTHROPIC_MODEL', 'claude-haiku-5-5')
    res = _post('https://api.anthropic.com/v1/messages',
                {'x-api-key': key, 'anthropic-version': '2023-06-01'},
                {'model': model, 'max_tokens': 300, 'messages': [{'role': 'user', 'content': [
                    {'type': 'image', 'source': {'type': 'base64', 'media_type': 'image/jpeg', 'data': base64.b64encode(jpeg).decode()}},
                    {'type': 'text', 'text': PROMPT}]}]})
    return ''.join(b.get('text', '') for b in res['content'])


def _ask_openai(jpeg):
    key = os.environ.get('OPENAI_API_KEY')
    model = os.environ.get('RENTALINK_OPENAI_MODEL')
    if not key or not model:
        raise RuntimeError('用 openai 时需要设置 OPENAI_API_KEY 和 RENTALINK_OPENAI_MODEL')
    res = _post('https://api.openai.com/v1/chat/completions',
                {'authorization': f'Bearer {key}'},
                {'model': model, 'messages': [{'role': 'user', 'content': [
                    {'type': 'text', 'text': PROMPT},
                    {'type': 'image_url', 'image_url': {'url': 'data:image/jpeg;base64,' + base64.b64encode(jpeg).decode()}}]}]})
    return res['choices'][0]['message']['content']


def parse(text):
    m = re.search(r'\{.*\}', text, re.S)
    if not m:
        raise ValueError(f'模型没有返回 JSON：{text[:200]}')
    r = json.loads(m.group(0))
    if r.get('zone') not in ZONES:
        raise ValueError(f'zone 不合法：{r.get("zone")}')
    w = r.get('windscreen_yaw')
    if w is not None and not -180 <= float(w) <= 180:
        raise ValueError(f'windscreen_yaw 超出范围：{w}')
    if r.get('person_or_hand') not in ('none', 'small', 'large'):
        raise ValueError(f'person_or_hand 不合法：{r.get("person_or_hand")}')
    for k in ('blurry', 'looks_level'):
        if not isinstance(r.get(k), bool):
            raise ValueError(f'{k} 应为 true / false：{r.get(k)}')
    return r


class Reviewer:
    """带缓存的全景判读。key 一般用帧时间，例如 '1.25'。"""

    def __init__(self, cache_path):
        load_env()
        self.cache_path = Path(cache_path)
        self.cache = json.loads(self.cache_path.read_text(encoding='utf-8')) if self.cache_path.exists() else {}
        self.provider = os.environ.get('RENTALINK_AI_PROVIDER', 'anthropic')
        if self.provider not in ('anthropic', 'openai', 'replay'):
            raise ValueError(f'RENTALINK_AI_PROVIDER 只能是 anthropic、openai 或 replay：{self.provider}')
        self.replay = None
        if self.provider == 'replay':
            path = os.environ.get('RENTALINK_AI_REPLAY')
            if not path:
                raise RuntimeError('replay 模式需要 RENTALINK_AI_REPLAY 指向答案文件')
            self.replay = json.loads(Path(path).read_text(encoding='utf-8'))

    def review(self, key, equirect_rgb):
        if key in self.cache:
            return self.cache[key]
        if self.provider == 'replay':
            if key not in self.replay:
                raise KeyError(f'replay 答案文件里没有 {key}')
            result = parse(json.dumps(self.replay[key]))
        else:
            jpeg = tick_image(equirect_rgb)
            text = _ask_anthropic(jpeg) if self.provider == 'anthropic' else _ask_openai(jpeg)
            result = parse(text)
        self.cache[key] = result
        self.cache_path.write_text(json.dumps(self.cache, ensure_ascii=False, indent=2), encoding='utf-8')
        return result
