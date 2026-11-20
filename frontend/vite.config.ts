import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// host: true 让同一 Wi-Fi 下的手机能用电脑的局域网 IP 打开（默认只监听 localhost）。
export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    port: 5174,
    // 车内漫游：上传、处理状态、生成的图片都由 media-service（Python，端口 8010）提供
    proxy: { '/api/tour': 'http://localhost:8010', '/media': 'http://localhost:8010' },
  },
  preview: { host: true, port: 4174 },
  // 全景查看器（three.js）约 630 kB，只在车辆详情页按需加载，不影响首屏
  build: { chunkSizeWarningLimit: 700 },
})
