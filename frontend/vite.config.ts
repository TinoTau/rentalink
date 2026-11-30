import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// host: true 让同一 Wi-Fi 下的手机能用电脑的局域网 IP 打开（默认只监听 localhost）。
export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    port: 5174,
    // 接口和图片都由后端（Rentalink.Api，端口 5180）提供；手机通过这台电脑转发，不直连后端。
    // 写 127.0.0.1 而不是 localhost：Windows 上 Node 会先试 IPv6，连不上时报 ECONNREFUSED。
    proxy: { '/api': 'http://127.0.0.1:5180' },
  },
  preview: { host: true, port: 4174, proxy: { '/api': 'http://127.0.0.1:5180' } },
  // 全景查看器（three.js）约 630 kB，只在车辆详情页按需加载，不影响首屏
  build: { chunkSizeWarningLimit: 700 },
})
