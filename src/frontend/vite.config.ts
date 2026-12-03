import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// En desarrollo, Vite reenvía /api a la API de .NET, así no hace falta configurar CORS.
// API_URL permite apuntar a otra dirección (por defecto el perfil http de launchSettings).
const apiUrl = process.env.API_URL ?? 'http://localhost:5135';

export default defineConfig({
  plugins: [react()],
  build: { chunkSizeWarningLimit: 800 },
  server: {
    port: 5173,
    proxy: { '/api': { target: apiUrl, changeOrigin: true } },
  },
  preview: {
    port: 4173,
    proxy: { '/api': { target: apiUrl, changeOrigin: true } },
  },
});
