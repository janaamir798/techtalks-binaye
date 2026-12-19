import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// The port is fixed because the API only accepts browser calls from http://localhost:5173 (CORS).
export default defineConfig({
  plugins: [react()],
  server: { port: 5173, strictPort: true },
})
