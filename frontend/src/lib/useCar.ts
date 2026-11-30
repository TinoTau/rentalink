import { carsApi } from '../api/cars'
import { useLoad } from './useLoad'

/** 租户页面用的车辆数据（按当前语言）。车不存在或已下架时 error 有值。 */
export function useCar(carId: string | undefined) {
  const { data, error } = useLoad(() => carsApi.get(carId ?? ''), [carId])
  return { car: data, error }
}
