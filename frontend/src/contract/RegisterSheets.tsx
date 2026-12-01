import type { HireRegisterDto, HireRegisterRowDto } from '../api/generated'
import { nzDate } from '../lib/dates'
import { Paper } from './Paper'

// 车辆与租户登记簿（REGISTER OF VEHICLES AND HIRERS），逐项照车主提供的模板（docs/register-template.png）：
// A4 横放，每页 10 行，列和表头文字和模板一致。蓝字是系统按合同填好的内容（打印、PDF 里是黑字），
// 空行留给手写（网站以外的租赁）。录入后租户取消、车主婉拒的也留着（记录租户意愿），
// 在最后一格写明，车主的备注写在同一格下面。

export const ROWS_PER_PAGE = 10

/** 模板里每列的宽度（按模板图片量出来的比例）。 */
/** 没有成行的申请：最后一格写这个，不写计划还车时间。 */
const NOT_HIRED: Record<string, string> = {
  withdrawn: 'Cancelled by hirer',
  cancelled: 'Cancelled by operator',
  declined: 'Declined by operator',
  no_show: 'Hirer did not show',
}

const COLUMNS: { head: string[]; width: number; cell: (r: HireRegisterRowDto) => string }[] = [
  { head: ['Agreement', 'No.'], width: 186, cell: (r) => r.reference },
  { head: ['Vehicle', 'make *'], width: 167, cell: (r) => r.make },
  { head: ['Vehicle', 'model *'], width: 183, cell: (r) => r.model },
  { head: ['Registration', 'plate *'], width: 203, cell: (r) => r.plate },
  { head: ['Hire start', 'date *'], width: 193, cell: (r) => nzDate(r.startDate) },
  { head: ['Hire start', 'time *'], width: 170, cell: (r) => r.startTime },
  { head: ['Hirer full', 'name *'], width: 288, cell: (r) => r.hirerName },
  { head: ['Hirer full address *', '(street, city, postcode, country)'], width: 485, cell: (r) => r.hirerAddress },
  {
    head: ['Return date', '& time'],
    width: 266,
    // 还没还车：先写计划的时间，标 planned；没成行的写原因
    cell: (r) => (!r.returned && NOT_HIRED[r.status]) || `${nzDate(r.returnDate)} ${r.returnTime}${r.returned ? '' : ' (planned)'}`,
  },
]

export function RegisterSheets({ register }: { register: HireRegisterDto }) {
  const pages: HireRegisterRowDto[][] = []
  for (let i = 0; i < register.rows.length; i += ROWS_PER_PAGE) pages.push(register.rows.slice(i, i + ROWS_PER_PAGE))
  if (pages.length === 0) pages.push([])
  const total = COLUMNS.reduce((sum, c) => sum + c.width, 0)

  return (
    <div id="sheets">
      {pages.map((rows, n) => (
        <Paper key={n} landscape className="register">
          <h3>REGISTER OF VEHICLES AND HIRERS</h3>
          <div className="reg-who">
            <span>Operator name: <span className={`reg-blank wide ${register.operatorName ? 'fl' : ''}`}>{register.operatorName}</span></span>
            <span>RSL / TSL No.: <span className={`reg-blank ${register.tslNumber ? 'fl' : ''}`}>{register.tslNumber}</span></span>
          </div>
          <p className="reg-note">One row per hire.&nbsp; * Required register details under clause 4.1.&nbsp; Other columns are recommended.</p>
          <table className="reg-table">
            <colgroup>{COLUMNS.map((c, i) => <col key={i} style={{ width: `${(c.width / total) * 100}%` }} />)}</colgroup>
            <thead>
              <tr>{COLUMNS.map((c, i) => <th key={i}>{c.head[0]}<br />{c.head[1]}</th>)}</tr>
            </thead>
            <tbody>
              {Array.from({ length: ROWS_PER_PAGE }, (_, i) => rows[i]).map((r, i) => (
                <tr key={i}>{COLUMNS.map((c, j) => (
                  <td key={j}>
                    {r && <span className="fl">{c.cell(r)}</span>}
                    {r?.note && j === COLUMNS.length - 1 && <span className="fl reg-note-cell">Note: {r.note}</span>}
                  </td>
                ))}</tr>
              ))}
            </tbody>
          </table>
          <div className="reg-foot">
            <p>Keep at least 3 years of hire transactions available for inspection.</p>
            <p>This register does not replace the signed rental agreement required under clause 4.2 and Schedule 4.</p>
            <p className="small">Prepared template, not an official NZTA form. Reference: Operator Licensing 2017, clause 4.1.{pages.length > 1 && <span className="reg-page">Page {n + 1} of {pages.length}</span>}</p>
          </div>
        </Paper>
      ))}
    </div>
  )
}
