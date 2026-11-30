import { useState, type ChangeEvent } from 'react'
import { ownerApi } from '../api/owner'
import { useLang, type T } from '../i18n'
import type { CarDocument, ComplianceItem, DocumentKind } from '../types'

// 一种登记资料：拍照（或上传 PDF）→ AI 读出字段 → 车主核对、修改 → 确认后写入车辆资料。
// AI 读错了直接在表单里改；没有配置 AI 时表单是空的，手动填写。
export function DocumentCard({
  kind,
  document,
  compliance,
  carId,
  onChanged,
}: {
  kind: DocumentKind
  document: CarDocument | undefined
  compliance?: ComplianceItem
  carId?: string
  onChanged: () => void
}) {
  const { t, lang } = useLang()
  const [doc, setDoc] = useState(document)
  const [fields, setFields] = useState<Record<string, string>>(() => toForm(document))
  const [busy, setBusy] = useState('')
  const [error, setError] = useState('')
  const [editing, setEditing] = useState(document !== undefined && document.status !== 'confirmed')

  const onFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    setBusy(t('识别中…', 'Reading…'))
    setError('')
    try {
      const next = await ownerApi.uploadDocument(kind.key, file, carId)
      setDoc(next)
      setFields(toForm(next))
      setEditing(true)
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy('')
    }
  }
  const confirm = async () => {
    if (!doc) return
    setBusy(t('保存中…', 'Saving…'))
    setError('')
    try {
      const values = Object.fromEntries(kind.fields.map((f) => [f.key, fields[f.key]?.trim() ? fields[f.key].trim() : null]))
      setDoc(await ownerApi.confirmDocument(doc.id, values))
      setEditing(false)
      onChanged()
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy('')
    }
  }

  const state = compliance?.state
  return (
    <section className="card pad doc">
      <div className="sum">
        <h2>{kind.label} {!kind.required && <span className="tag">{t('选填', 'Optional')}</span>}</h2>
        {state && <span className={`tag ${state === 'ok' ? 'ok' : state === 'soon' ? 'warn' : 'bad'}`}>{stateText(kind.key, state, t)}</span>}
        {!state && doc && <span className={`tag ${doc.status === 'confirmed' ? 'ok' : 'warn'}`}>{doc.status === 'confirmed' ? t('已确认', 'Confirmed') : t('待确认', 'To confirm')}</span>}
      </div>
      {compliance && state !== 'ok' && <div className={`flag ${state === 'soon' ? 'warn' : 'bad'}`}>{compliance.detail}</div>}
      <p className="hint">{kind.shootingTip}</p>

      {doc && !editing && (
        <dl className="specs">
          {kind.fields.filter((f) => doc.fields[f.key] && !otherLanguage(kind, f.key, lang)).map((f) => <div key={f.key}><dt>{f.label}</dt><dd className="pre">{show(f.type, doc.fields[f.key], t)}</dd></div>)}
        </dl>
      )}

      {doc && editing && (
        <div className="doc-form">
          {doc.status === 'recognized' && <div className="flag ok">{t('AI 已读出下面的内容，请对照照片核对，有错直接改。', 'The AI read the details below. Check them against the photo and fix anything wrong.')}</div>}
          {doc.error && <div className="flag warn">{doc.error}</div>}
          <div className="grid">
            {kind.fields.map((f) => (
              <label key={f.key} className={`field ${f.type === 'lines' || (f.type === 'text' && kind.key === 'policy') ? 'full' : ''} ${f.needed && !fields[f.key]?.trim() ? 'missing' : ''}`}>
                {f.label}{f.needed && <span className="need"> *</span>}
                {f.type === 'bool' ? (
                  <select value={fields[f.key] ?? ''} onChange={(e) => setFields({ ...fields, [f.key]: e.target.value })}>
                    <option value="">{t('没读到', 'Not found')}</option><option value="true">{t('是', 'Yes')}</option><option value="false">{t('否', 'No')}</option>
                  </select>
                ) : f.type === 'lines' ? (
                  <textarea value={fields[f.key] ?? ''} onChange={(e) => setFields({ ...fields, [f.key]: e.target.value })} />
                ) : (
                  <input
                    type={f.type === 'date' ? 'date' : 'text'}
                    inputMode={f.type === 'int' || f.type === 'money' ? 'numeric' : undefined}
                    value={fields[f.key] ?? ''}
                    onChange={(e) => setFields({ ...fields, [f.key]: e.target.value })}
                  />
                )}
              </label>
            ))}
          </div>
          <div className="bar">
            <button className="btn" disabled={!!busy} onClick={confirm}>{t('确认并保存', 'Confirm and save')}</button>
            <a className="chip" href={doc.fileUrl} target="_blank" rel="noreferrer">{t('看原图', 'View original')}</a>
          </div>
        </div>
      )}

      {error && <div className="flag bad">{error}</div>}
      <div className="bar">
        <label className={`btn ${doc ? 'ghost' : ''} upload-btn ${busy ? 'disabled' : ''}`}>
          {busy || (doc ? t('重新拍摄', 'Shoot again') : kind.acceptsPdf ? t('拍照或上传 PDF', 'Photo or PDF') : t('拍照', 'Take photo'))}
          <input type="file" accept={kind.acceptsPdf ? 'image/*,application/pdf' : 'image/*'} hidden disabled={!!busy} onChange={onFile} />
        </label>
        {doc && !editing && <button className="chip" onClick={() => setEditing(true)}>{t('修改', 'Edit')}</button>}
      </div>
    </section>
  )
}

function stateText(key: string, state: string, t: T) {
  if (key === 'service') return { ok: t('未到期', 'Not due'), soon: t('快到了', 'Due soon'), expired: t('该保养了', 'Due now') }[state] ?? state
  return { ok: t('有效', 'Valid'), soon: t('快到期', 'Expiring'), expired: t('已过期', 'Expired'), missing: t('缺少', 'Missing') }[state] ?? state
}

function toForm(doc: CarDocument | undefined): Record<string, string> {
  return Object.fromEntries(Object.entries(doc?.fields ?? {}).map(([k, v]) => [k, v ?? '']))
}

function show(type: string, value: string | undefined, t: T) {
  if (type === 'bool') return value === 'true' ? t('是', 'Yes') : t('否', 'No')
  return value
}

/**
 * 保单这类资料有中英两栏（coverType / coverTypeEn）。只看不改时只显示当前语言那一栏；
 * 点「修改」时两栏都显示，车主可以两种语言都核对。
 */
function otherLanguage(kind: DocumentKind, key: string, lang: 'zh' | 'en'): boolean {
  const keys = new Set(kind.fields.map((f) => f.key))
  return lang === 'en' ? keys.has(key + 'En') : key.endsWith('En') && keys.has(key.slice(0, -2))
}
