import { Link, useParams } from 'react-router-dom'
import { ownerApi } from '../../api/owner'
import { GuidedCapture } from '../../components/GuidedCapture'
import { PageHeader } from '../../components/PageHeader'
import { Loading } from '../../components/Loading'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { Photo } from '../../types'

// 车主登记的外观照片：8 个角度，和交接时的角度一样，详情页按这个顺序展示。
export function OwnerPhotosPage() {
  const carId = useParams().carId ?? ''
  const { t } = useLang()
  const car = useLoad(() => ownerApi.car(carId), [carId])
  const guide = useLoad(ownerApi.guide, [])
  if (car.error) return <div className="page"><main><div className="flag bad">{car.error}</div></main></div>
  if (!car.data || !guide.data) return <Loading />

  const replace = (photo: Photo) => {
    car.set({ ...car.data!, listingPhotos: [...car.data!.listingPhotos.filter((p) => p.angle !== photo.angle), photo] })
    return photo
  }
  return (
    <div className="page">
      <PageHeader
        title={t('外观照片', 'Exterior photos')}
        sub={`${car.data.car.name} · ${t('白天、光线均匀时拍', 'shoot in even daylight')}`}
        actions={<Link className="chip" to={`/owner/cars/${carId}`}>‹ {t('返回', 'Back')}</Link>}
      />
      <main>
        <GuidedCapture
          angles={guide.data.angles.filter((a) => a.key !== 'dashboard')}
          photos={car.data.listingPhotos}
          aiEnabled={guide.data.aiEnabled}
          carType={car.data.car.type}
          upload={async (angle, file) => replace(await ownerApi.uploadListingPhoto(carId, angle, file))}
        />
        <p className="hint">{t('照片原样展示，不做修图。AI 只检查角度、是否拍全、清晰度和亮度，不判断车况。', 'Photos are shown as taken, without retouching. The AI only checks the angle, framing, sharpness and brightness, not the car\'s condition.')}</p>
      </main>
    </div>
  )
}
