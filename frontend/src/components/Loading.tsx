import { useLang } from '../i18n'

export function Loading() {
  const { t } = useLang()
  return <div className="page"><p className="hint loading">{t('加载中…', 'Loading…')}</p></div>
}
