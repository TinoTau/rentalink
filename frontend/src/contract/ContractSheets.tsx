import { useLayoutEffect, useRef, type ReactNode } from 'react'
import type { Car, IntentDraft, Owner } from '../types'
import { nzDate } from '../lib/dates'
import { findPickup, findReturn } from '../lib/places'
import { quote } from '../lib/eligibility'

// 4 页 A4 租赁合同，版式照车主提供的 VEHICLE RENTAL AGREEMENT 模板。
// 蓝字是按意向和车辆资料预填的内容（打印出来是黑字）；空着的格子留给取车时当面填写。

const PAPER_W = 794 // A4 宽 210mm 在 96dpi 下的像素
const PAPER_H = 1123

type Size = 's' | 'm' | 'l' | 'xl'

function F({ v, size = 'm' }: { v?: string | number; size?: Size }) {
  const filled = v !== undefined && v !== ''
  return <span className={`fl ${size} ${filled ? '' : 'blank'}`}>{filled ? v : ' '}</span>
}

function Box({ on }: { on: boolean }) {
  return <>{on ? '[x]' : '[  ]'}</>
}

function Sheet({ n, sub, no, plate, children }: { n: number; sub: string; no: string; plate: string; children: ReactNode }) {
  const wrap = useRef<HTMLDivElement>(null)
  const paper = useRef<HTMLDivElement>(null)

  // 屏幕上按容器宽度等比缩小预览；打印时 CSS 去掉缩放，按真实 A4 输出。
  useLayoutEffect(() => {
    const w = wrap.current
    const p = paper.current
    if (!w || !p) return
    const fit = () => {
      const scale = w.clientWidth / PAPER_W
      w.style.height = `${PAPER_H * scale}px`
      p.style.transform = `scale(${scale})`
    }
    fit()
    const ro = new ResizeObserver(fit)
    ro.observe(w)
    return () => ro.disconnect()
  }, [])

  return (
    <div className="paper-wrap" ref={wrap}>
      <div className="paper" ref={paper}>
        <h3>VEHICLE RENTAL AGREEMENT</h3>
        <p className="subt">{sub}</p>
        <p>Agreement No.: <F v={no} />&nbsp;&nbsp;&nbsp;&nbsp;Vehicle plate: <F v={plate} /></p>
        <div className="rule" />
        {children}
        <div className="foot">
          Prepared template - not an official NZTA form. Complete all applicable fields before signing.<br />
          All 4 pages and any signed attachments form one agreement.<span>Page {n} of 4</span>
        </div>
      </div>
    </div>
  )
}

export function ContractSheets({ car, owner, d }: { car: Car; owner: Owner; d: IntentDraft }) {
  const ins = car.insurance
  const q = quote(car, d)
  const no = `R${d.start.replaceAll('-', '')}-${car.plate}`
  const driver = d.driverIsHirer
    ? { name: d.hirerName, address: d.hirerAddress, phone: d.hirerPhone }
    : { name: d.driverName, address: d.driverAddress, phone: d.driverPhone }
  const pickup = findPickup(car, d.pickup)
  const ret = findReturn(car, d.return)
  const money = (n: number) => n.toLocaleString('en-NZ')
  const head = { no, plate: car.plate }

  return (
    <div id="sheets">
      <Sheet n={1} sub="Parties, vehicle, hire period and authorised drivers" {...head}>
        <h4>1. RENTAL SERVICE OPERATOR</h4>
        <p>Full legal name: <F v={owner.fullName} size="xl" /></p>
        <p>Trading name (if any): <F v={owner.tradingName} size="l" />&nbsp; RSL / TSL No.: <F v={owner.tsl} /></p>
        <p>Full address: <F v={owner.address} size="xl" /></p>
        <p>Contact phone during hire: <F v={owner.phone} />&nbsp; Email: <F v={owner.email} size="l" /></p>

        <h4>2. HIRER</h4>
        <p>Full legal name / company name: <F v={d.hirerName} size="l" /></p>
        <p>Permanent address (including country): <F v={d.hirerAddress} size="l" /></p>
        <p>Temporary NZ address (if applicable): <F v={d.hirerNzAddress} size="l" /></p>
        <p>Phone: <F v={d.hirerPhone} size="l" />&nbsp; Email: <F v={d.hirerEmail} size="l" /></p>

        <h4>3. VEHICLE AND HIRE PERIOD</h4>
        <p>Make: <F v={car.make} />&nbsp; Model: <F v={car.model} />&nbsp; Plate: <F v={car.plate} /></p>
        <p>Hire starts: <F v={nzDate(d.start)} /> at <F v={d.startTime} size="s" /> (New Zealand local time)</p>
        <p>Vehicle due back: <F v={nzDate(d.end)} /> at <F v={d.endTime} size="s" /> (New Zealand local time)</p>
        <p>Collection location: <F v={pickup.en} size="xl" /></p>
        <p>Permitted return location(s): <F v={ret.en} size="l" /></p>
        <p>Odometer out: <F /> km&nbsp;&nbsp; Fuel / battery level out: <F /></p>
        <p>Existing damage / condition report attachment reference: <F /></p>

        <h4>4. PERSON TAKING POSSESSION / MAIN DRIVER</h4>
        <p>Full name: <F v={driver.name} size="l" />&nbsp; Date of birth: <F v={nzDate(d.dob)} /></p>
        <p>Full address: <F v={driver.address} size="xl" /></p>
        <p>Phone: <F v={driver.phone} />&nbsp; Driver licence No.: <F v={d.licenceNo} size="l" /></p>
        <p>Licence expiry: <F v={nzDate(d.licenceExpiry)} />&nbsp; Issuing country / state: <F v={d.licenceCountry} /></p>
        <p>Class / conditions: <F v={d.licenceClass} />&nbsp; Licence checked by: <F /></p>

        <h4>5. OTHER AUTHORISED DRIVERS / RESTRICTIONS</h4>
        <p>Full name(s): <F v={d.otherDrivers.trim().replace(/\n+/g, '; ')} size="xl" /></p>
        <p>Driver restrictions (age, licence, etc.; write None if none): <F v={`Min age ${car.minAge}; licence held ${car.minLicenceYears}+ yr`} size="l" /></p>
        <p className="small">Only authorised drivers holding a current, valid licence appropriate for this vehicle may drive. Attach a signed additional-driver sheet if needed. The operator must check each intended driver's licence before permitting driving.</p>
      </Sheet>

      <Sheet n={2} sub="Charges and insurance - complete the actual agreed terms" {...head}>
        <h4>6. HIRE CHARGES (NZD)</h4>
        <p>Hire rate: $<F v={car.dailyRate} size="s" /> per <Box on={false} /> hour <Box on /> day <Box on={false} /> week <Box on={false} /> month</p>
        <p>Number of units: <F v={q.days} size="s" />&nbsp; Base hire charge: $<F v={money(q.hire)} size="s" />&nbsp; GST: <F v="N/A" size="s" /></p>
        <p>Total agreed hire charge (including applicable GST): $<F v={money(q.total)} /></p>
        <p>Payment due date / method: <F v="In person at collection" size="l" /></p>
        <p>Bond / deposit: $<F v={car.bond || 'None'} size="s" />&nbsp; Refund timing and deductions: <F /></p>
        <p>Kilometres included: <F v={car.kmIncluded.en} size="s" />&nbsp; Extra distance rate: $<F v={car.extraKmRate.toFixed(2)} size="s" /> per km</p>
        <p>Fuel / charging return requirement and rate: <F v="Return full; shortfall charged at cost" size="l" /></p>
        <p>Late return charge / calculation (or None): <F v="Over 1 hour late = 1 extra day" size="l" /></p>
        <p>Early return adjustment / refund terms (or None): <F v="None" size="l" /></p>
        <p>Other charges, triggers and amounts (or None): <F v={ret.fee ? `One-way return fee $${ret.fee}` : 'None'} size="l" /></p>
        <p className="small">All charges must be disclosed and agreed before signing. Any change to the return time, hire period or charges must be agreed by both parties. No additional charge is authorised merely because a field has been left blank.</p>

        <h4>7. VEHICLE INSURANCE AND LIABILITY</h4>
        <p>Before this agreement is entered into, the operator offers vehicle insurance for the full hire period. Insurance is provided by the operator if accepted below. The hirer may instead arrange comparable insurance approved by the operator. If comparable cover is not provided, the operator may refuse the hire.</p>
        <p>Select one: <Box on /> Operator cover accepted&nbsp; <Box on={false} /> Approved alternative cover</p>
        <p>Insurer / policy reference: <F v={`${ins.insurer} / ${ins.policyRef}`} size="l" /></p>
        <p>Insurance premium: <Box on /> Included in hire charge&nbsp; <Box on={false} /> Separate: $<F size="s" /></p>
        <p>Period of cover: <F v={`${nzDate(d.start)} ${d.startTime} - ${nzDate(d.end)} ${d.endTime}`} size="l" /></p>
        <p>Cover / limits (vehicle, theft and third-party loss): <F v="Vehicle damage, theft; third-party per policy schedule" size="l" /></p>
        <p>Hirer liability for covered loss / damage: <F v="Up to the excess per event" size="l" /></p>
        <p>Standard excess per event: $<F v={money(ins.excess)} size="s" />&nbsp; Additional excess and trigger: <F v={ins.extraExcessEn ?? 'None'} /></p>
        <p>Exclusions / uninsured loss and extent of hirer liability: <F v="See policy exclusions; hirer liable in full for excluded loss" size="l" /></p>
        <p>Policy wording / schedule supplied (title, version, pages): <F v={ins.policyRef} /></p>
        <p>Alternative cover evidence and operator approval (if used): <F /></p>
        <p className="small">Insurance descriptions and liability terms must match the actual policy and cover offered. Attach and supply the applicable policy terms before signing. Liability remains subject to applicable law; this agreement does not remove rights that cannot lawfully be excluded.</p>
      </Sheet>

      <Sheet n={3} sub="Vehicle use, care, incidents and cancellation" {...head}>
        <h4>8. LAWFUL USE AND DRIVER RESPONSIBILITIES</h4>
        <p>The hirer must not use or allow the vehicle to carry passengers for hire or reward unless the rental licence holder knows it is hired for use in a passenger service licensed under Part 4A of the Land Transport Act 1998. Any such use must also be covered by the applicable insurance.</p>
        <p>Passenger-service use: <Box on /> Not permitted&nbsp; <Box on={false} /> Operator informed and permitted</p>
        <p>If permitted, passenger operator / TSL No.: <F size="l" /></p>
        <p>The hirer must not sublet or hire the vehicle to another person, allow use outside the hirer's authority, or permit driving without a current licence appropriate for the vehicle. No driver may use the vehicle in circumstances offending sections 56, 57 or 58 of the Land Transport Act 1998 (including applicable alcohol or drug offences).</p>
        <p>The vehicle must not be used in a race, speed test, rally or contest, or in breach of the Land Transport Act 1998, Land Transport (Road User) Rule 2004, or any other road traffic legislation, rules or bylaws. Passenger numbers and gross vehicle mass must not exceed the limits in the vehicle's certificate of loading.</p>
        <p>Drive and park safely and lawfully, secure the vehicle and keys, and use the correct fuel. Maintain fuel, oil, coolant and tyre pressures at the manufacturer's safe levels. Do not open a hot cooling system. If a warning light appears, stop safely where required and contact the operator before continuing if safety or damage is in doubt.</p>
        <p>Additional road / area / towing / use restrictions (or None): <F v="South Island only - no inter-island ferry; no unsealed roads; no towing" size="xl" /></p>

        <h4>9. ACCIDENTS, DAMAGE, BREAKDOWN AND REPAIRS</h4>
        <p>For an accident, stop safely, assist injured people and call 111 where emergency assistance is required. Comply with legal reporting duties, exchange driver and vehicle details, record the scene where safe, and contact the operator promptly. Report any damage, theft or breakdown to the operator as soon as practicable.</p>
        <p>Stop using an unsafe vehicle. Contact the operator or roadside assistance before arranging towing or repairs, except urgent action reasonably needed for safety or to prevent further damage. Keep relevant receipts. The operator will coordinate necessary assistance, assessment and repairs and provide a safe, roadworthy vehicle.</p>
        <p>Roadside assistance name / phone: <F v={car.roadside} size="l" /></p>
        <p>Repair / towing cost responsibilities, subject to law and insurance: <F /></p>
        <p>Replacement vehicle / hire-charge adjustment if unavailable: <F /></p>

        <h4>10. CANCELLATION AND CONSEQUENCES</h4>
        <p>Hirer may cancel in these circumstances / notice required: <F v="Any reason; see charges below" /></p>
        <p>Operator may cancel in these circumstances / notice required: <F /></p>
        <p>Cancellation charges / refunds / bond settlement: <F v={`Free if ${car.freeCancelDays}+ days before hire; otherwise 1 day hire`} size="l" /></p>
        <p>Return / collection arrangements and each party's obligations: <F /></p>
        <p className="small">Cancellation terms are subject to statutory rights and remedies. Nothing in this agreement excludes rights or obligations that cannot lawfully be excluded.</p>
      </Sheet>

      <Sheet n={4} sub="Infringements, agreement attachments and signatures" {...head}>
        <h4>11. INFRINGEMENT FEES - SELECT ONE OPTION</h4>
        <p><Box on /> A. No credit-card debiting of infringement fees under this agreement.</p>
        <p className="small">If A is selected, the operator may refer an infringement to the issuing authority and provide lawful hirer / driver details. This section gives no authority to debit a credit card for an infringement fee.</p>
        <p><Box on={false} /> B. Credit-card infringement process below applies (complete fee and sign).</p>
        <p className="small">If B is selected, the hirer may be charged infringement fees for offences during the hire covered by clause 4.5(2): speeding, traffic-signal or toll offences detected by approved vehicle surveillance equipment, and specified unlawful road parking. Credit-card debiting is permitted only after all applicable legal notification and timing requirements have been met.</p>
        <p className="small">The operator undertakes to send copies of the infringement notice and reminder notice as soon as practicable. The hirer may challenge, complain about, query or object to the alleged offence with the issuing enforcement authority, and seek a court hearing within 56 days of the infringement notice or 28 days of the reminder notice, as applicable.</p>
        <p className="small">Within five working days of receiving the infringement notice, the operator will forward it and this agreement to the hirer's permanent address and notify the hirer that receipt of a reminder notice will lead to a debit for the infringement fee. If only a reminder notice is received, the operator will forward it and this agreement within five working days and notify the hirer of the intended debit. The operator will retain the required records and remit any fee collected to the issuing authority as required by clause 4.5.</p>
        <p>Administration fee for each infringement debit (specific NZD amount): $<F size="s" /></p>
        <p className="small">For option B only, the hirer confirms in writing that the above liability, notice process and challenge / court-hearing rights were explained and notified at hiring, and authorises lawful debits under this section. Card details are handled separately through a secure payment process.</p>
        <p>Hirer signature for B: <F size="l" />&nbsp; Date: <F /></p>

        <h4>12. ATTACHMENTS AND ADDITIONAL AGREED TERMS</h4>
        <p>Attachments (title / version / number of pages): <F v={`Insurance policy ${ins.policyRef}; condition report`} size="l" /></p>
        <p>Additional terms (or None): <F v="None" size="l" /></p>

        <h4>13. ACCEPTANCE AND HANDOVER</h4>
        <p>The parties agree to the completed details and terms on all four pages and the listed attachments. All applicable blanks, charges and insurance terms have been completed before signature. The hirer acknowledges receiving the agreement and attachments and having the opportunity to ask for an explanation.</p>
        <p>The operator will provide the hirer with a copy and explain the agreement on request. The hirer must keep a copy in the vehicle throughout the hire and produce it without delay when an enforcement officer requests inspection.</p>
        <p>Hirer full name / authorised representative: <F v={d.hirerName} size="l" /></p>
        <p>Signature: <F size="l" />&nbsp; Date: <F />&nbsp; Time: <F size="s" /></p>
        <p>Operator representative full name: <F v={owner.fullName} size="l" /></p>
        <p>Signature: <F size="l" />&nbsp; Date: <F />&nbsp; Time: <F size="s" /></p>
        <p>Agreement and listed attachments supplied to hirer: <Box on /> Paper&nbsp; <Box on={false} /> Electronic</p>
      </Sheet>
    </div>
  )
}
