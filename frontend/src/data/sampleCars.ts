import type { Car, Owner, Panorama, PanoramaSpot } from '../types'

// 示例数据：车主、车辆、保单都是编的。接上后端后，这个文件删除。
// 照片、全景、保单 PDF 在 public/samples/<车辆>/，由 tools/sample-assets/ 的脚本生成，都标了 SAMPLE。

const pages = { use: 2, excess: 4, drivers: 5, exclusions: 7 } // 示例保单固定的页码

function photos(id: string) {
  return [
    { src: `/samples/${id}/photo-front.jpg`, label: '正面' },
    { src: `/samples/${id}/photo-side.jpg`, label: '侧面' },
    { src: `/samples/${id}/photo-rear.jpg`, label: '尾部' },
  ]
}

function frontSeats(id: string, extra: PanoramaSpot[] = []): Panorama {
  return {
    id: 'front', label: '前排', kind: 'image', src: `/samples/${id}/pano-front.jpg`,
    spots: [
      { yaw: 0, pitch: -16, text: '中控屏：支持 Apple CarPlay / Android Auto（示例）' },
      { yaw: 24, pitch: -11, text: '仪表：车速、里程、油量（右舵车，方向盘在右边）' },
      { yaw: 0, pitch: -48, text: '杯架和 USB-C 充电口' },
      ...extra,
    ],
  }
}

export const owners: Owner[] = [
  { id: 'tino', name: 'Tino', fullName: 'Sample Owner One', tradingName: '', tsl: 'SAMPLE-1234567', address: '1 Sample St, Christchurch', phone: '021 000 0001', email: 'owner@example.com' },
  { id: 'amy', name: 'Amy', fullName: 'Sample Owner Amy', tradingName: '', tsl: 'SAMPLE-2345678', address: '2 Sample St, Queenstown', phone: '021 000 0002', email: 'amy@example.com' },
  { id: 'ben', name: 'Ben', fullName: 'Sample Owner Ben', tradingName: '', tsl: 'SAMPLE-3456789', address: '3 Sample St, Christchurch', phone: '021 000 0003', email: 'ben@example.com' },
]

const chc = { zh: '基督城', en: 'Christchurch', fee: 0 }
const chcAirport = { zh: '基督城机场', en: 'Christchurch Airport', fee: 0 }
const zqn = { zh: '皇后镇', en: 'Queenstown', fee: 0 }
const zqnAirport = { zh: '皇后镇机场', en: 'Queenstown Airport', fee: 0 }

export const cars: Car[] = [
  {
    id: 'rav4', ownerId: 'tino', name: 'Toyota RAV4', make: 'Toyota', model: 'RAV4 AWD', year: 2019, plate: 'SAMPLE1',
    type: 'SUV', seats: 5, bags: 3, fuel: '汽油', transmission: '自动', drive: '四驱', color: '#4a6fa5',
    photos: photos('rav4'),
    panoramas: [
      frontSeats('rav4', [{ yaw: 180, pitch: -20, text: '后排座椅，可放倒扩大后备箱' }]),
      { id: 'rear', label: '后排', kind: 'image', src: '/samples/rav4/pano-rear.jpg', spots: [
        { yaw: 90, pitch: -25, text: 'ISOFIX 儿童座椅固定点（后排两侧）' },
        { yaw: 0, pitch: -5, text: '前排座椅背后有收纳袋' },
      ] },
    ],
    dailyRate: 95, minDays: 3, minAge: 21, minLicenceYears: 1,
    kmIncluded: { zh: '不限', en: 'Unlimited' }, extraKmRate: 0,
    fuelRule: '满油取、满油还；未加满按 $3.50/L 补', bond: 0, freeCancelDays: 7,
    pickups: [chc, chcAirport],
    returns: [chc, chcAirport, { zh: '皇后镇机场', en: 'Queenstown Airport', fee: 150 }],
    rules: ['不可吸烟', '可带宠物（需提前说）', '不可坐渡轮去北岛', '冬季随车配雪链'],
    snowChains: true, roadside: 'Insurer roadside (sample) 0800 000 000',
    insurance: {
      insurer: 'Sample Insurer', policyRef: 'POL-SAMPLE-01', coverType: '商业租赁综合险', coversHire: true,
      cover: '车损、盗抢、第三方责任 $20,000,000', excess: 2000,
      extraExcess: '25 岁以下另加 $1,000', extraExcessEn: 'Driver under 25: +$1,000',
      drivers: '21 岁以上；持照满 1 年；接受附 NZTA 认可翻译或 IDP 的海外驾照',
      exclusions: ['未封闭道路（碎石路）及 Skippers Road 等指定道路', '渡轮运输期间', '未登记驾驶人驾驶', '酒驾、药驾'],
      pdf: '/samples/rav4/policy.pdf', pages,
    },
  },
  {
    id: 'estima', ownerId: 'amy', name: 'Toyota Estima', make: 'Toyota', model: 'Estima Hybrid', year: 2016, plate: 'SAMPLE2',
    type: 'MPV', seats: 7, bags: 4, fuel: '油电混动', transmission: '自动', drive: '两驱', color: '#7a8a6e',
    photos: photos('estima'),
    // 车内漫游不写在这里：由 media-service 根据车主上传的视频生成，详情页从接口读取。
    panoramas: [
      { id: 'video', label: '实拍视频（测试）', kind: 'video', src: '/samples/estima/pano-video-test.mp4', spots: [] },
      { ...frontSeats('estima', [{ yaw: 180, pitch: -15, text: '第二、三排共 5 个座位' }]), label: '示例渲染图' },
    ],
    dailyRate: 120, minDays: 3, minAge: 25, minLicenceYears: 2,
    kmIncluded: { zh: '每天 300 km', en: '300 km per day' }, extraKmRate: 0.3,
    fuelRule: '满油取、满油还', bond: 0, freeCancelDays: 14,
    pickups: [zqn, zqnAirport], returns: [zqn, zqnAirport],
    rules: ['不可吸烟', '不可带宠物', '不可坐渡轮去北岛', '不走碎石路'],
    snowChains: false, roadside: 'Insurer roadside (sample) 0800 000 000',
    insurance: {
      insurer: 'Sample Insurer', policyRef: 'POL-SAMPLE-02', coverType: '商业租赁综合险', coversHire: true,
      cover: '车损、盗抢、第三方责任 $20,000,000', excess: 3000, extraExcess: null, extraExcessEn: null,
      drivers: '25 岁以上；持照满 2 年',
      exclusions: ['所有未封闭道路', '冰雪路面未装雪链', '渡轮运输期间', '酒驾、药驾'],
      pdf: '/samples/estima/policy.pdf', pages,
    },
  },
  {
    id: 'aqua', ownerId: 'ben', name: 'Toyota Aqua', make: 'Toyota', model: 'Aqua Hybrid', year: 2018, plate: 'SAMPLE3',
    type: '小型车', seats: 5, bags: 2, fuel: '油电混动', transmission: '自动', drive: '两驱', color: '#b5574a',
    photos: photos('aqua'),
    panoramas: [frontSeats('aqua')],
    dailyRate: 55, minDays: 2, minAge: 21, minLicenceYears: 1,
    kmIncluded: { zh: '不限', en: 'Unlimited' }, extraKmRate: 0,
    fuelRule: '满油取、满油还', bond: 0, freeCancelDays: 3,
    pickups: [chc], returns: [chc],
    rules: ['不可吸烟', '不可带宠物', '不可坐渡轮去北岛', '冬季不去高山山口'],
    snowChains: false, roadside: 'Insurer roadside (sample) 0800 000 000',
    insurance: {
      insurer: 'Sample Insurer', policyRef: 'POL-SAMPLE-03', coverType: '商业租赁综合险', coversHire: true,
      cover: '车损、盗抢、第三方责任 $10,000,000', excess: 1500,
      extraExcess: '25 岁以下另加 $500', extraExcessEn: 'Driver under 25: +$500',
      drivers: '21 岁以上；持照满 1 年',
      exclusions: ['未封闭道路', '渡轮运输期间', '酒驾、药驾'],
      pdf: '/samples/aqua/policy.pdf', pages,
    },
  },
]

export function findCar(id: string | undefined): Car | undefined {
  return cars.find((c) => c.id === id)
}

export function ownerOf(car: Car): Owner {
  const owner = owners.find((o) => o.id === car.ownerId)
  if (!owner) throw new Error(`车辆 ${car.id} 的车主 ${car.ownerId} 不存在`)
  return owner
}
