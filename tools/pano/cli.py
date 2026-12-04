"""车内全景处理的命令行，由后端（Rentalink.Api 的 PanoTool）调用。

  python cli.py analyze <source.insv> <工作目录>    结果写到 <工作目录>/analysis.json
  python cli.py build                              从标准输入读 JSON（一辆车所有通过的拍摄），生成可走动的漫游，结果以 JSON 打到标准输出
  python cli.py spin <帧目录> <输出目录>              车外 360：绕车一圈的视频帧 → 等角度的一组画面，结果以 JSON 打到标准输出

需要 ffmpeg / ffprobe 在 PATH 里，以及 pip install -r requirements.txt。出错时退出码非 0，最后一行是原因。
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from pano import build, process, spin  # noqa: E402


def main(argv):
    if len(argv) == 3 and argv[0] == 'analyze':
        process.analyze(Path(argv[1]), Path(argv[2]))
    elif argv == ['build']:
        result = build.build(json.load(sys.stdin), log=lambda step: print(f'[build] {step}', file=sys.stderr, flush=True))
        print(json.dumps(result, ensure_ascii=False))
    elif len(argv) == 3 and argv[0] == 'spin':
        result = spin.build(Path(argv[1]), Path(argv[2]), log=lambda step: print(f'[spin] {step}', file=sys.stderr, flush=True))
        print(json.dumps(result, ensure_ascii=False))
    else:
        sys.exit(__doc__)


if __name__ == '__main__':
    main(sys.argv[1:])
