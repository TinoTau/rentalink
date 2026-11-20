"""生成示例车辆外观图、车主登记测试照片（车牌、rego / WOF 标签、仪表盘、门框铭牌）。

都是绘制的示意图，每张都标了 SAMPLE。拿到实拍照片后替换同名文件即可。

用法：python make_photos.py <前端 public/samples 目录> <登记测试照片目录>
依赖：playwright（python -m playwright install chromium）
"""
import asyncio
import os
import sys
from pathlib import Path

from playwright.async_api import async_playwright

CARS = {
    'rav4': dict(color='#4a6fa5', dark='#2f4c78', plate='SAMPLE1', body='suv', colour='BLUE', name='Toyota RAV4', year=2019, vin='JTMSAMPLE0RAV40001', seats=5,
                 odo=86420, fuel=0.8, rego='2027-03-14', wof='2027-05', tyre='240 kPa (35 psi)'),
    'estima': dict(color='#7a8a6e', dark='#56634c', plate='SAMPLE2', body='mpv', colour='GREEN', name='Toyota Estima', year=2016, vin='JTMSAMPLE0EST00002', seats=7,
                   odo=132870, fuel=0.6, rego='2026-12-20', wof='2026-12', tyre='230 kPa (33 psi)'),
    'aqua': dict(color='#b5574a', dark='#843c32', plate='SAMPLE3', body='hatch', colour='RED', name='Toyota Aqua', year=2018, vin='JTMSAMPLE0AQU00003', seats=5,
                 odo=64210, fuel=0.45, rego='2027-01-08', wof='2027-02', tyre='230 kPa (33 psi)'),
}

SCENE = """
<defs>
  <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#8fb8e8"/><stop offset="1" stop-color="#dbe9f7"/></linearGradient>
  <linearGradient id="lake" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5aa7c2"/><stop offset="1" stop-color="#3d8aa6"/></linearGradient>
</defs>
<rect width="1600" height="1000" fill="url(#sky)"/>
<path d="M0 520 L180 330 L300 420 L470 250 L620 400 L760 300 L930 440 L1100 280 L1260 410 L1420 300 L1600 430 L1600 600 L0 600Z" fill="#6f819d"/>
<path d="M410 312 L470 250 L530 318 L500 300 L470 320 L440 300Z M1040 345 L1100 280 L1160 340 L1130 325 L1100 340 L1070 322Z M1370 345 L1420 300 L1470 345 L1445 335 L1420 348 L1395 333Z" fill="#f2f5f9"/>
<rect y="560" width="1600" height="90" fill="url(#lake)"/>
<rect y="640" width="1600" height="360" fill="#8a8f86"/>
<rect y="640" width="1600" height="24" fill="#a3a79d"/>
"""

SHAPES = {  # 侧面车身：车顶高度、车窗、整体长度
    'suv': dict(roof=430, belt=560, front=1290, rear=330, wheel=(520, 1110), r=82),
    'mpv': dict(roof=390, belt=555, front=1320, rear=300, wheel=(500, 1130), r=78),
    'hatch': dict(roof=470, belt=575, front=1250, rear=380, wheel=(540, 1080), r=70),
}


def side_svg(c):
    s = SHAPES[c['body']]
    roof, belt, fr, rr = s['roof'], s['belt'], s['front'], s['rear']
    w1, w2 = s['wheel']
    ground = 790
    body = (f"M{rr} {ground - 40} L{rr} {belt} Q{rr} {roof + 30} {rr + 70} {roof} L{fr - 280} {roof} "
            f"Q{fr - 210} {roof} {fr - 150} {belt - 30} L{fr - 20} {belt} Q{fr + 10} {belt + 20} {fr} {ground - 40} Z")
    glass = (f"M{rr + 40} {belt - 12} L{rr + 40} {roof + 50} Q{rr + 50} {roof + 18} {rr + 90} {roof + 18} "
             f"L{fr - 290} {roof + 18} Q{fr - 230} {roof + 22} {fr - 180} {belt - 12} Z")
    pillars = ''.join(f'<rect x="{x}" y="{roof + 14}" width="18" height="{belt - roof - 24}" fill="#222"/>' for x in ((rr + fr) / 2 - 120, (rr + fr) / 2 + 120))
    wheels = ''.join(
        f'<circle cx="{x}" cy="{ground - s["r"] + 8}" r="{s["r"]}" fill="#1c1c1e"/>'
        f'<circle cx="{x}" cy="{ground - s["r"] + 8}" r="{s["r"] * 0.55}" fill="#b9bcc2"/>'
        f'<circle cx="{x}" cy="{ground - s["r"] + 8}" r="{s["r"] * 0.15}" fill="#5c5f66"/>' for x in (w1, w2))
    arches = ''.join(f'<circle cx="{x}" cy="{ground - s["r"] + 8}" r="{s["r"] + 14}" fill="#1a1a1a"/>' for x in (w1, w2))
    return f"""{SCENE}
<ellipse cx="{(rr + fr) / 2}" cy="{ground + 6}" rx="{(fr - rr) / 2 + 40}" ry="22" fill="rgb(0 0 0/28%)"/>
<path d="{body}" fill="{c['color']}"/>
<path d="M{rr} {ground - 40} L{fr} {ground - 40} L{fr} {ground - 85} L{rr} {ground - 90}Z" fill="{c['dark']}"/>
{arches}
<path d="{glass}" fill="#26323f" opacity=".9"/>
<path d="M{rr + 60} {roof + 30} L{fr - 320} {roof + 30} L{fr - 360} {roof + 60} L{rr + 70} {roof + 60}Z" fill="#fff" opacity=".18"/>
{pillars}
<rect x="{fr - 40}" y="{belt + 10}" width="34" height="22" rx="6" fill="#fff6d0"/>
<rect x="{rr - 4}" y="{belt + 6}" width="18" height="34" rx="4" fill="#c0262d"/>
<rect x="{(rr + fr) / 2 - 40}" y="{belt + 40}" width="60" height="10" rx="5" fill="{c['dark']}"/>
{wheels}"""


def rear_svg(c):
    h = {'suv': 300, 'mpv': 340, 'hatch': 260}[c['body']]
    top = 760 - h - 140
    return f"""{SCENE}
<ellipse cx="800" cy="796" rx="380" ry="26" fill="rgb(0 0 0/30%)"/>
<rect x="550" y="690" width="90" height="100" rx="14" fill="#1c1c1e"/><rect x="960" y="690" width="90" height="100" rx="14" fill="#1c1c1e"/>
<path d="M480 760 L480 {top + 120} Q485 {top + 20} 560 {top} L1040 {top} Q1115 {top + 20} 1120 {top + 120} L1120 760Z" fill="{c['color']}"/>
<path d="M545 {top + 130} Q550 {top + 40} 600 {top + 30} L1000 {top + 30} Q1050 {top + 40} 1055 {top + 130}Z" fill="#26323f"/>
<rect x="490" y="{top + 160}" width="120" height="56" rx="10" fill="#c0262d"/><rect x="990" y="{top + 160}" width="120" height="56" rx="10" fill="#c0262d"/>
<rect x="480" y="700" width="640" height="60" fill="{c['dark']}"/>
<rect x="680" y="{top + 230}" width="240" height="70" rx="8" fill="#fff" stroke="#222" stroke-width="5"/>
<text x="800" y="{top + 284}" font-family="Arial Black, Arial, sans-serif" font-weight="900" font-size="52" text-anchor="middle" fill="#111">{c['plate']}</text>
<text x="800" y="{top + 214}" font-family="Arial, sans-serif" font-size="26" text-anchor="middle" fill="#fff" opacity=".85">{c['name'].split()[0].upper()}</text>"""


def front_svg(c):
    h = {'suv': 300, 'mpv': 340, 'hatch': 260}[c['body']]
    top = 760 - h - 140
    return f"""{SCENE}
<ellipse cx="800" cy="796" rx="380" ry="26" fill="rgb(0 0 0/30%)"/>
<rect x="550" y="690" width="90" height="100" rx="14" fill="#1c1c1e"/><rect x="960" y="690" width="90" height="100" rx="14" fill="#1c1c1e"/>
<path d="M480 760 L480 {top + 140} Q490 {top + 30} 580 {top} L1020 {top} Q1110 {top + 30} 1120 {top + 140} L1120 760Z" fill="{c['color']}"/>
<path d="M560 {top + 150} Q570 {top + 40} 630 {top + 30} L970 {top + 30} Q1030 {top + 40} 1040 {top + 150}Z" fill="#26323f"/>
<path d="M600 {top + 60} L700 {top + 60} L660 {top + 140} L580 {top + 140}Z" fill="#fff" opacity=".15"/>
<rect x="500" y="{top + 190}" width="150" height="50" rx="14" fill="#f4f1e6"/><rect x="950" y="{top + 190}" width="150" height="50" rx="14" fill="#f4f1e6"/>
<rect x="680" y="{top + 200}" width="240" height="70" rx="10" fill="#1d1f22"/>
<rect x="480" y="700" width="640" height="60" fill="{c['dark']}"/>
<rect x="700" y="{top + 290}" width="200" height="56" rx="8" fill="#fff" stroke="#222" stroke-width="4"/>
<text x="800" y="{top + 334}" font-family="Arial Black, Arial, sans-serif" font-weight="900" font-size="42" text-anchor="middle" fill="#111">{c['plate']}</text>"""


def stamp(w, h):
    return (f'<g><rect x="{w - 330}" y="{h - 70}" width="300" height="46" rx="10" fill="rgb(0 0 0/70%)"/>'
            f'<text x="{w - 180}" y="{h - 38}" font-family="Arial, sans-serif" font-weight="700" font-size="24" text-anchor="middle" fill="#fff">SAMPLE · 示意图</text></g>')


def svg_page(inner, w=1600, h=1000):
    return f'<html><body style="margin:0"><svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{inner}{stamp(w, h)}</svg></body></html>'


def card_page(inner, w=1200, h=900, bg='#5d6b78'):
    """登记测试照片：模拟手机拍到的一张卡片 / 标签。"""
    return f"""<html><body style="margin:0;width:{w}px;height:{h}px;background:radial-gradient(circle at 30% 20%,#8795a3,{bg});display:grid;place-items:center;font-family:Arial,Helvetica,sans-serif">
{inner}
<div style="position:absolute;right:24px;bottom:24px;padding:8px 14px;border-radius:10px;background:rgb(0 0 0/70%);color:#fff;font:700 22px Arial">SAMPLE · TEST ONLY · NOT VALID</div></body></html>"""


def month_name(ym):
    y, m = ym.split('-')[:2]
    return ['JAN', 'FEB', 'MAR', 'APR', 'MAY', 'JUN', 'JUL', 'AUG', 'SEP', 'OCT', 'NOV', 'DEC'][int(m) - 1], y


def rego_label(c):
    d = c['rego'].split('-')
    return card_page(f"""<div style="width:620px;padding:28px 32px;border-radius:18px;background:#fff;transform:rotate(-3deg);box-shadow:0 18px 40px rgb(0 0 0/35%)">
<div style="font:700 22px Arial;color:#555">VEHICLE LICENCE · SAMPLE</div>
<div style="display:flex;justify-content:space-between;align-items:end;margin-top:14px">
 <div><div style="font:13px Arial;color:#777">PLATE</div><div style="font:900 64px Arial Black,Arial">{c['plate']}</div></div>
 <div style="text-align:right"><div style="font:13px Arial;color:#777">EXPIRES</div><div style="font:900 44px Arial">{d[2]}/{d[1]}/{d[0]}</div></div>
</div>
<div style="margin-top:14px;font:20px Arial;color:#333">{c['name'].upper()} · {c['year']} · {c['colour']}</div></div>""")


def wof_label(c):
    mon, y = month_name(c['wof'])
    return card_page(f"""<div style="width:440px;height:440px;border-radius:50%;background:#fff;display:grid;place-items:center;transform:rotate(4deg);box-shadow:0 18px 40px rgb(0 0 0/35%);border:14px solid #2d6cdf">
<div style="text-align:center"><div style="font:700 19px Arial;color:#2d6cdf">WARRANT OF FITNESS · SAMPLE</div>
<div style="font:900 96px Arial Black,Arial;line-height:1">{mon}</div><div style="font:900 72px Arial Black,Arial">{y}</div>
<div style="font:700 30px Arial;margin-top:6px">{c['plate']}</div></div></div>""")


def dashboard(c):
    fuel_deg = -90 + 180 * c['fuel']
    return card_page(f"""<div style="width:980px;height:420px;border-radius:200px 200px 60px 60px;background:#0d0f12;display:flex;align-items:center;justify-content:space-around;box-shadow:inset 0 0 60px #000">
<svg width="300" height="300" viewBox="-150 -150 300 300"><circle r="130" fill="none" stroke="#333" stroke-width="10"/>
 {''.join(f'<line x1="0" y1="-128" x2="0" y2="-110" stroke="#ccc" stroke-width="4" transform="rotate({a})"/>' for a in range(-120, 121, 30))}
 <line x1="0" y1="0" x2="0" y2="-110" stroke="#ff5a36" stroke-width="6" transform="rotate(-100)"/><text y="60" fill="#ccc" font-size="26" text-anchor="middle" font-family="Arial">km/h</text></svg>
<div style="text-align:center;color:#e8f2ff"><div style="font:700 22px Arial;color:#8aa4c4">ODO</div><div style="font:700 72px 'Courier New',monospace;letter-spacing:4px">{c['odo']:,}</div><div style="font:24px Arial;color:#8aa4c4">km</div>
 <div style="margin-top:18px;font:20px Arial;color:#6c8">READY</div></div>
<svg width="240" height="240" viewBox="-120 -120 240 240"><path d="M-90 0 A90 90 0 0 1 90 0" fill="none" stroke="#333" stroke-width="14"/>
 <text x="-92" y="34" fill="#ccc" font-size="24" font-family="Arial">E</text><text x="78" y="34" fill="#ccc" font-size="24" font-family="Arial">F</text>
 <line x1="0" y1="0" x2="0" y2="-84" stroke="#ff5a36" stroke-width="6" transform="rotate({fuel_deg})"/><text y="70" fill="#ccc" font-size="22" text-anchor="middle" font-family="Arial">FUEL</text></svg>
</div>""", bg='#22262b')


def door_placard(c):
    return card_page(f"""<div style="width:700px;padding:26px 30px;background:#f3f3ee;border:3px solid #222;transform:rotate(2deg);box-shadow:0 18px 40px rgb(0 0 0/35%);font:20px Arial">
<div style="font:700 24px Arial;margin-bottom:10px">VEHICLE IDENTIFICATION · SAMPLE</div>
<table style="width:100%;border-collapse:collapse;font:22px Arial">
<tr><td style="padding:6px 0;color:#555">VIN</td><td style="font:700 26px 'Courier New',monospace">{c['vin']}</td></tr>
<tr><td style="padding:6px 0;color:#555">MODEL</td><td>{c['name'].upper()} {c['year']}</td></tr>
<tr><td style="padding:6px 0;color:#555">SEATING CAPACITY</td><td>{c['seats']}</td></tr>
<tr><td style="padding:6px 0;color:#555">COLD TYRE PRESSURE</td><td>{c['tyre']}</td></tr></table></div>""")


async def main():
    samples, reg = Path(sys.argv[1]), Path(sys.argv[2])
    async with async_playwright() as p:
        browser = await p.chromium.launch(executable_path=os.environ.get('CHROME_PATH') or None)
        page = await browser.new_page(viewport={'width': 1600, 'height': 1000})

        async def shot(html, path, w, h):
            path.parent.mkdir(parents=True, exist_ok=True)
            await page.set_viewport_size({'width': w, 'height': h})
            await page.set_content(html)
            await page.screenshot(path=str(path), type='jpeg', quality=82)
            print(path)

        for car, c in CARS.items():
            for view, fn in (('side', side_svg), ('front', front_svg), ('rear', rear_svg)):
                await shot(svg_page(fn(c)), samples / car / f'photo-{view}.jpg', 1600, 1000)
            for name, fn in (('2-rego-label', rego_label), ('2-wof-label', wof_label), ('3-dashboard', dashboard), ('4-door-placard', door_placard)):
                await shot(fn(c), reg / car / f'{name}.jpg', 1200, 900)
            await shot(svg_page(rear_svg(c)), reg / car / '1-plate.jpg', 1600, 1000)
        await browser.close()


asyncio.run(main())
