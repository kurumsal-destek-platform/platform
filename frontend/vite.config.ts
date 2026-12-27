import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Geliştirmede API ayrı adreste (5235). Oturum çerezleri ancak aynı adresten gelirse çalışır; bu yüzden
// /api ve /hubs Vite üzerinden yönlendirilir. Docker'da aynı işi nginx yapar.
const target = process.env.VITE_API_PROXY ?? 'http://localhost:5235'
const proxy = {
  '/api': { target, changeOrigin: false },
  '/hubs': { target, changeOrigin: false, ws: true },
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: { proxy },
  preview: { proxy },
  build: { chunkSizeWarningLimit: 600 },
})
