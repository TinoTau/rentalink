import { Link, useParams } from 'react-router-dom'
import { ownerApi, requestsApi } from '../../api/owner'
import { Loading } from '../../components/Loading'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { Car } from '../../types'
import { ContractView } from '../ContractPage'

// 车主：按租车申请预填好的合同（和租客看到的同一份），下载 PDF 打印，当面签字。
export function OwnerContractPage() {
  const { requestId = '' } = useParams()
  const { t } = useLang()
  const { data, error } = useLoad(async () => {
    const r = await requestsApi.get(requestId)
    const car = await ownerApi.car(r.summary.carId)
    return { r, car: car.car }
  }, [requestId])
  if (error) return <div className="page"><main><div className="flag bad">{error}</div></main></div>
  if (!data) return <Loading />
  const { r, car } = data
  if (!car.insurance) return <div className="page"><main><div className="flag bad">{t('这台车还没有保单，合同的保险部分填不了。', 'This car has no policy yet, so the insurance part of the agreement can\'t be filled.')}</div></main></div>
  const translation = r.licence?.translationIncluded ? r.licence.translationRef ?? '' : null
  return (
    <ContractView
      car={car as Car}
      owner={car.owner}
      d={{ ...r.intent, reference: r.summary.reference, translation, longTerm: !!r.licence?.isLicence && !r.licence.expiry }}
      back={<Link className="chip" to={`/owner/requests/${requestId}`}>‹ {t('申请', 'Request')}</Link>}
      onDownloaded={() => requestsApi.contractDownloaded(requestId)}
    />
  )
}
