"""生成示例保单 PDF（虚构的保险公司和条款，每页都标 SAMPLE），用于测试保单链接和以后的 AI 保单解读。

页码固定：第 2 页用途（是否承保出租）、第 4 页免赔额、第 5 页驾驶人要求、第 7 页除外条款，
和 frontend/src/data/sampleCars.ts 里 insurance.pages 一致。

另外生成一份「只承保私人用途」的保单（test-assets/policies/），用来测试「不承保出租 → 不能上架」。

用法：python make_policies.py <前端 public/samples 目录> <test-assets 目录>
依赖：reportlab
"""
import sys
from pathlib import Path

from reportlab.lib.pagesizes import A4
from reportlab.lib.units import mm
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen import canvas

for name, file in (('Body', 'DejaVuSans.ttf'), ('Bold', 'DejaVuSans-Bold.ttf')):
    try:
        pdfmetrics.registerFont(TTFont(name, file))
    except Exception:  # 没有 DejaVu 字体时用内置 Helvetica
        pdfmetrics.registerFont(TTFont(name, '/usr/share/fonts/truetype/dejavu/' + file))

POLICIES = {
    'rav4': dict(ref='POL-SAMPLE-01', insured='Sample Owner One', tsl='SAMPLE-1234567', vehicle='2019 Toyota RAV4 AWD', plate='SAMPLE1',
                 vin='JTMSAMPLE0RAV40001', period=('01/06/2026', '31/05/2027'), premium='$2,480.00', hire=True,
                 excess='$2,000', extra='Additional $1,000 where the driver is under 25 years of age.',
                 drivers=['Aged 21 years or over.', 'Held a full licence for at least 1 year.',
                          'Overseas licences accepted with an NZTA-approved English translation or International Driving Permit.'],
                 cover='$20,000,000',
                 exclusions=['Driving on unsealed (gravel) roads, and on Skippers Road and other roads named in the operator agreement.',
                             'Loss or damage while the vehicle is on a ferry or in transit by sea.',
                             'Any driver not recorded on the rental agreement.',
                             'Any driver under the influence of alcohol or drugs above legal limits.']),
    'estima': dict(ref='POL-SAMPLE-02', insured='Sample Owner Amy', tsl='SAMPLE-2345678', vehicle='2016 Toyota Estima Hybrid', plate='SAMPLE2',
                   vin='JTMSAMPLE0EST00002', period=('16/01/2026', '15/01/2027'), premium='$2,910.00', hire=True,
                   excess='$3,000', extra=None,
                   drivers=['Aged 25 years or over.', 'Held a full licence for at least 2 years.'],
                   cover='$20,000,000',
                   exclusions=['Driving on any unsealed road.', 'Driving on snow or ice without snow chains fitted.',
                               'Loss or damage while the vehicle is on a ferry or in transit by sea.',
                               'Any driver under the influence of alcohol or drugs above legal limits.']),
    'aqua': dict(ref='POL-SAMPLE-03', insured='Sample Owner Ben', tsl='SAMPLE-3456789', vehicle='2018 Toyota Aqua Hybrid', plate='SAMPLE3',
                 vin='JTMSAMPLE0AQU00003', period=('01/09/2026', '31/08/2027'), premium='$1,620.00', hire=True,
                 excess='$1,500', extra='Additional $500 where the driver is under 25 years of age.',
                 drivers=['Aged 21 years or over.', 'Held a full licence for at least 1 year.'],
                 cover='$10,000,000',
                 exclusions=['Driving on unsealed roads.', 'Loss or damage while the vehicle is on a ferry or in transit by sea.',
                             'Any driver under the influence of alcohol or drugs above legal limits.']),
}

# 只承保私人用途：用来测试「不承保出租」的拒绝流程
PRIVATE_ONLY = dict(POLICIES['aqua'], ref='POL-SAMPLE-PRIVATE', hire=False, premium='$720.00')

W, H = A4
M = 20 * mm


class Doc:
    def __init__(self, path, p):
        self.c = canvas.Canvas(str(path), pagesize=A4)
        self.c.setTitle(f"Sample Insurer Ltd - Motor Vehicle Policy {p['ref']} (SAMPLE)")
        self.p = p
        self.page = 0

    def start(self, title):
        self.page += 1
        c = self.c
        c.setFillColorRGB(0.09, 0.27, 0.55)
        c.rect(0, H - 28 * mm, W, 28 * mm, fill=1, stroke=0)
        c.setFillColorRGB(1, 1, 1)
        c.setFont('Bold', 15)
        c.drawString(M, H - 14 * mm, 'Sample Insurer Ltd')
        c.setFont('Body', 9)
        c.drawString(M, H - 20 * mm, f"Commercial Motor Vehicle Policy · {self.p['ref']}")
        c.drawRightString(W - M, H - 14 * mm, 'SAMPLE - FICTITIOUS - NOT AN INSURANCE CONTRACT')
        c.setFillColorRGB(0, 0, 0)
        c.setFont('Bold', 16)
        c.drawString(M, H - 42 * mm, title)
        self.y = H - 54 * mm
        # 斜向水印
        c.saveState()
        c.setFillColorRGB(0.85, 0.85, 0.85)
        c.setFont('Bold', 64)
        c.translate(W / 2, H / 2)
        c.rotate(35)
        c.drawCentredString(0, 0, 'SAMPLE')
        c.restoreState()

    def para(self, text, bold=False, size=10.5, gap=4):
        c = self.c
        c.setFont('Bold' if bold else 'Body', size)
        words, line = text.split(), ''
        for w in words:
            trial = f'{line} {w}'.strip()
            if pdfmetrics.stringWidth(trial, 'Bold' if bold else 'Body', size) > W - 2 * M:
                c.drawString(M, self.y, line)
                self.y -= size * 1.45
                line = w
            else:
                line = trial
        if line:
            c.drawString(M, self.y, line)
            self.y -= size * 1.45
        self.y -= gap

    def row(self, k, v):
        self.c.setFont('Body', 10.5)
        self.c.drawString(M, self.y, k)
        self.c.setFont('Bold', 10.5)
        self.c.drawString(M + 62 * mm, self.y, v)
        self.y -= 16

    def end(self):
        c = self.c
        c.setFont('Body', 8.5)
        c.setFillColorRGB(0.4, 0.4, 0.4)
        c.drawString(M, 12 * mm, 'Generated test document for Rentalink. Not issued by any insurer.')
        c.drawRightString(W - M, 12 * mm, f'Page {self.page} of 8')
        c.setFillColorRGB(0, 0, 0)
        c.showPage()


def build(path, p):
    path.parent.mkdir(parents=True, exist_ok=True)
    d = Doc(path, p)

    d.start('1. Policy schedule')
    for k, v in (('Policy number', p['ref']), ('Insured', p['insured']), ('Transport Service Licence', p['tsl']),
                 ('Vehicle', p['vehicle']), ('Registration plate', p['plate']), ('VIN', p['vin']),
                 ('Period of insurance', f"{p['period'][0]} to {p['period'][1]}"), ('Annual premium (incl. GST)', p['premium']),
                 ('Cover type', 'Comprehensive' + (' - rental use' if p['hire'] else ' - private use'))):
        d.row(k, v)
    d.end()

    d.start('2. Use of the vehicle')
    if p['hire']:
        d.para('The vehicle is insured while used for hire or reward as a self-drive rental vehicle by the insured, '
               'who holds a current rental Transport Service Licence, and while used for private purposes.', bold=True)
        d.para('Cover applies only when the hire is under a written rental agreement and every driver is recorded on that agreement.')
    else:
        d.para('The vehicle is insured for social, domestic and pleasure purposes only.', bold=True)
        d.para('There is no cover while the vehicle is let on hire or used for hire or reward, including peer-to-peer or self-drive rental.', bold=True)
    d.para('There is no cover while the vehicle carries passengers for hire or reward.')
    d.end()

    d.start('3. Definitions')
    for t in ('"Excess" means the amount you must pay towards each claim.',
              '"Driver" means any person in charge of the vehicle with the consent of the insured.',
              '"Unsealed road" means any road without a tar-sealed or concrete surface.',
              '"Rental agreement" means the written agreement between the insured and the hirer for the hire of the vehicle.'):
        d.para(t)
    d.end()

    d.start('4. Excess')
    d.row('Basic excess per claim', p['excess'])
    d.y -= 6
    d.para(p['extra'] or 'No additional excess applies.')
    d.para('Where more than one excess applies, the excesses are added together.')
    d.end()

    d.start('5. Who may drive')
    d.para('The vehicle may be driven only by a person who meets all of the following:', bold=True)
    for t in p['drivers'] + ['Is recorded as a driver on the rental agreement (rental use).']:
        d.para('•  ' + t)
    d.end()

    d.start('6. What we cover')
    for t in ('Accidental loss of or damage to the vehicle, including theft.',
              f"Legal liability to third parties for property damage up to {p['cover']} per event.",
              'Reasonable towing costs to the nearest repairer after a covered event.'):
        d.para('•  ' + t)
    d.end()

    d.start('7. Exclusions')
    d.para('We will not pay for loss, damage or liability arising from:', bold=True)
    for t in p['exclusions'] + ['Racing, rallies, speed tests or contests.', 'Carrying passengers for hire or reward.']:
        d.para('•  ' + t)
    d.end()

    d.start('8. Claims and roadside assistance')
    d.para('Report any accident, theft or damage as soon as practicable.')
    d.row('Claims (sample)', '0800 000 000')
    d.row('Roadside assistance (sample)', '0800 000 000')
    d.end()

    d.c.save()
    print(path)


def main():
    samples, tests = Path(sys.argv[1]), Path(sys.argv[2])
    for car, p in POLICIES.items():
        build(samples / car / 'policy.pdf', p)
    build(tests / 'policies' / 'private-use-only.pdf', PRIVATE_ONLY)


if __name__ == '__main__':
    main()
