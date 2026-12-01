import { useEffect, useState } from 'react'
import type { HireRegisterRowDto } from '../../api/generated'
import { Link } from 'react-router-dom'
import { requestsApi } from '../../api/owner'
import { Loading } from '../../components/Loading'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { downloadContractPdf } from '../../contract/downloadPdf'
import { RegisterSheets } from '../../contract/RegisterSheets'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'

// 车主：车辆与租户登记簿。租户或车主下载 / 打印合同后，这次租赁自动录入一行；取消、婉拒的不录入。
export function OwnerRegisterPage() {
  const { t } = useLang()
  const toast = useToast()
  const { data, error, set: setData } = useLoad(requestsApi.register, [])
  const [busy, setBusy] = useState(false)

  // 登记簿是横放的 A4：在这个页面打印时把纸张方向改成横向
  useEffect(() => {
    const style = document.createElement('style')
    style.textContent = '@page { size: A4 landscape; margin: 0; }'
    document.head.appendChild(style)
    return () => style.remove()
  }, [])

  if (error) return <div className="page"><main><div className="flag bad">{error}</div></main></div>
  if (!data) return <Loading />

  const download = async () => {
    setBusy(true)
    try {
      await downloadContractPdf(`register-of-vehicles-and-hirers-${new Date().toLocaleDateString('en-CA')}.pdf`, 'landscape')
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="page">
      <PageHeader
        title={t('车辆与租户登记簿', 'Register of vehicles and hirers')}
        sub={t(`${data.rows.length} 次租赁`, `${data.rows.length} hire${data.rows.length === 1 ? '' : 's'}`)}
        actions={<><Link className="chip" to="/owner/requests">{t('租车申请', 'Requests')}</Link><Link className="chip" to="/owner">‹ {t('我的车', 'My cars')}</Link></>}
      />
      <main>
        <div className="flag">{t(
          '租户或你下载、打印合同后，这次租赁自动录入一行，之后不会删除：租户取消、你婉拒或取消的，最后一格写明原因，你可以在下面加备注。已还车的按还车拍照的时间，还没还的先写计划时间（planned）。按规定至少保留 3 年，网站上的记录会一直保留。',
          'A hire is entered automatically once you or the renter download or print the agreement, and is never removed: if it is later withdrawn, declined or cancelled, the last column says so and you can add a note below. Returned hires show the time of the return photos; others show the planned return (planned). Keep at least 3 years; the records here are kept.',
        )}</div>
        {!data.tslNumber && <div className="flag warn">{t('还没填 TSL 编号，表头会空着。', 'No TSL number yet, so the header will be blank.')} <Link to="/owner/profile">{t('去填写', 'Add it')}</Link></div>}
        <div className="bar">
          <button className="btn" disabled={busy} onClick={download}>{busy ? t('正在生成 PDF…', 'Creating the PDF…') : t('下载 PDF', 'Download PDF')}</button>
          <button className="btn ghost" onClick={() => window.print()}>{t('直接打印', 'Print')}</button>
        </div>
        <RegisterSheets register={data} />
        {data.rows.length > 0 && (
          <section className="card pad register-notes">
            <h2>{t('备注', 'Notes')}</h2>
            <p className="hint">{t('备注会写进登记簿这一行的最后一格（最多 40 字，放得进打印的格子）。', 'Notes go into the last column of that row (up to 40 characters, so it fits the printed cell).')}</p>
            {data.rows.map((r) => (
              <NoteRow key={r.requestId} row={r} onSaved={(row) => setData({ ...data, rows: data.rows.map((x) => (x.requestId === row.requestId ? row : x)) })} />
            ))}
          </section>
        )}
      </main>
    </div>
  )
}

/** 登记簿一行：编号、租户、状态，加一个备注框。 */
function NoteRow({ row, onSaved }: { row: HireRegisterRowDto; onSaved: (row: HireRegisterRowDto) => void }) {
  const { t } = useLang()
  const toast = useToast()
  const [note, setNote] = useState(row.note ?? '')
  const [busy, setBusy] = useState(false)
  const changed = note.trim() !== (row.note ?? '')
  const save = async () => {
    setBusy(true)
    try {
      const saved = await requestsApi.setRegisterNote(row.requestId, note)
      setNote(saved.note ?? '')
      onSaved(saved)
      toast(t('备注已保存', 'Note saved'))
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }
  return (
    <div className="register-note">
      <div><Link to={`/owner/requests/${row.requestId}`}>{row.reference}</Link> · {row.hirerName} · {row.plate} · <span className="muted">{row.statusText}</span></div>
      <div className="bar">
        <input value={note} maxLength={40} placeholder={t('例如：租户打印合同后电话取消', 'e.g. hirer cancelled by phone')} onChange={(e) => setNote(e.target.value)} />
        <button className="btn ghost" disabled={busy || !changed} onClick={save}>{busy ? t('保存中…', 'Saving…') : t('保存', 'Save')}</button>
      </div>
    </div>
  )
}
