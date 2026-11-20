"""命令行版的车内漫游生成（和 media-service 后台用的是同一套代码：media-service/app/pano/）。
平时车主在网页上传即可，这个工具用来调试或离线处理一段视频。

用法（在仓库根目录或任意目录）：
  python tools/pano-tour/make_tour.py auto   <输入.insv> <输出目录>
      自动：AI 判读选机位，需要 AI 接口（配置见 .env.example）
  python tools/pano-tour/make_tour.py manual <输入.insv> <输出目录> 名称=秒:前挡风方位 ...
      手动：例 third_row=4.05:-146 second_row=1.05:-165 front_seats=2.05:180
输出：每个机位一张修好图的 JPG、tour.json。
"""
import json
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'media-service'))
from PIL import Image  # noqa: E402

from app.pano import color, tour  # noqa: E402


def prepare(insv: Path, out: Path) -> Path:
    out.mkdir(parents=True, exist_ok=True)
    src = out / 'source.insv'
    if not src.exists():
        shutil.copyfile(insv, src)
    return out


def write(out: Path, chosen: list, refs: list):
    images = color.harmonize([tour.render(c) for c in chosen], [tour.render(c, 1536, 768) for c in refs])
    result = []
    for c, img in zip(chosen, images):
        name = f"tour-{c['zone']}.jpg"
        Image.fromarray(img).save(out / name, quality=86)
        result.append({'zone': c['zone'], 'label': tour.ZONE_LABEL.get(c['zone'], c['zone']), 'file': name,
                       'time': c['time'], 'windscreen_yaw': c['windscreen_yaw']})
        print(out / name)
    (out / 'tour.json').write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')


def main():
    if len(sys.argv) < 4 or sys.argv[1] not in ('auto', 'manual'):
        raise SystemExit(__doc__)
    mode, insv, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    d = prepare(insv, out)
    if mode == 'auto':
        cands = tour.analyze(d, lambda stage, done, total: print(f'{stage} {done}/{total}', end='\r'))
        pool = [{**c, 'upload_seq': 1, 'upload_dir': str(d)} for c in cands]
        chosen = tour.choose(pool)
        if not chosen:
            raise SystemExit('没有可用的帧：相机一直在晃，或 AI 没认出车内位置 / 前挡风。')
        write(out, chosen, tour.references(pool))
        return
    tour.stitch(d / 'source.insv', d / 'stitched.mp4')
    gravity = tour.Gravity(d / 'source.insv')
    chosen = []
    for spec in sys.argv[4:]:
        zone, rest = spec.split('=')
        sec, _, yaw = rest.partition(':')
        _, err = gravity.at(float(sec))
        if err > tour.ERROR_MAX:
            print(f'注意：{sec} 秒时手在加速（重力误差 {err:.2f}），可能不水平，换个时刻试试')
        chosen.append({'zone': zone, 'time': float(sec), 'windscreen_yaw': float(yaw or 0), 'upload_dir': str(d)})
    chosen.sort(key=lambda c: tour.ZONE_ORDER.index(c['zone']) if c['zone'] in tour.ZONE_ORDER else 99)
    write(out, chosen, chosen)


if __name__ == '__main__':
    main()
