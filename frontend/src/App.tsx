import { Navigate, Route, Routes } from 'react-router-dom'
import { RequireOwner } from './auth/session'
import { useLang } from './i18n'
import { CarDetailPage } from './pages/CarDetailPage'
import { CarListPage } from './pages/CarListPage'
import { ContractPage } from './pages/ContractPage'
import { HandoverPage } from './pages/HandoverPage'
import { IntentPage } from './pages/IntentPage'
import { OwnerCarPage } from './pages/owner/OwnerCarPage'
import { OwnerHandoversPage } from './pages/owner/OwnerHandoversPage'
import { OwnerHomePage } from './pages/owner/OwnerHomePage'
import { OwnerLoginPage } from './pages/owner/OwnerLoginPage'
import { OwnerPhotosPage } from './pages/owner/OwnerPhotosPage'
import { OwnerProfilePage } from './pages/owner/OwnerProfilePage'
import { OwnerSpinPage } from './pages/owner/OwnerSpinPage'
import { OwnerTourPage } from './pages/owner/OwnerTourPage'
import { OwnerRequestsPage } from './pages/owner/OwnerRequestsPage'
import { OwnerRequestPage } from './pages/owner/OwnerRequestPage'
import { OwnerContractPage } from './pages/owner/OwnerContractPage'
import { OwnerRegisterPage } from './pages/owner/OwnerRegisterPage'
import { OwnerRenterPage, OwnerRentersPage } from './pages/owner/OwnerRentersPage'

// 路由的唯一定义。/owner/** 要车主登录；租户页面和交接拍照（/handover/:id）不用登录。
// 切换语言时整组页面重新加载（key 变了），接口按新语言重新读一遍。
export default function App() {
  const { lang } = useLang()
  return (
    <Routes key={lang}>
      <Route path="/" element={<CarListPage />} />
      <Route path="/cars/:carId" element={<CarDetailPage />} />
      <Route path="/cars/:carId/intent" element={<IntentPage />} />
      <Route path="/cars/:carId/contract" element={<ContractPage />} />
      <Route path="/handover/:handoverId" element={<HandoverPage />} />
      <Route path="/owner/login" element={<OwnerLoginPage />} />
      <Route path="/owner" element={<RequireOwner><OwnerHomePage /></RequireOwner>} />
      <Route path="/owner/profile" element={<RequireOwner><OwnerProfilePage /></RequireOwner>} />
      <Route path="/owner/cars/:carId" element={<RequireOwner><OwnerCarPage /></RequireOwner>} />
      <Route path="/owner/cars/:carId/photos" element={<RequireOwner><OwnerPhotosPage /></RequireOwner>} />
      <Route path="/owner/cars/:carId/tour" element={<RequireOwner><OwnerTourPage /></RequireOwner>} />

      <Route path="/owner/cars/:carId/spin" element={<RequireOwner><OwnerSpinPage /></RequireOwner>} />
      <Route path="/owner/cars/:carId/handovers" element={<RequireOwner><OwnerHandoversPage /></RequireOwner>} />
      <Route path="/owner/requests" element={<RequireOwner><OwnerRequestsPage /></RequireOwner>} />
      <Route path="/owner/requests/:requestId" element={<RequireOwner><OwnerRequestPage /></RequireOwner>} />
      <Route path="/owner/requests/:requestId/contract" element={<RequireOwner><OwnerContractPage /></RequireOwner>} />
      <Route path="/owner/register" element={<RequireOwner><OwnerRegisterPage /></RequireOwner>} />
      <Route path="/owner/renters" element={<RequireOwner><OwnerRentersPage /></RequireOwner>} />
      <Route path="/owner/renters/:renterId" element={<RequireOwner><OwnerRenterPage /></RequireOwner>} />
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
