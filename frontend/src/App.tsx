import { Navigate, Route, Routes } from 'react-router-dom'
import { CarDetailPage } from './pages/CarDetailPage'
import { CarListPage } from './pages/CarListPage'
import { ContractPage } from './pages/ContractPage'
import { IntentPage } from './pages/IntentPage'
import { OwnerTourPage } from './pages/OwnerTourPage'

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<CarListPage />} />
      <Route path="/cars/:carId" element={<CarDetailPage />} />
      <Route path="/cars/:carId/intent" element={<IntentPage />} />
      <Route path="/cars/:carId/contract" element={<ContractPage />} />
      <Route path="/owner/cars/:carId/tour" element={<OwnerTourPage />} />
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
