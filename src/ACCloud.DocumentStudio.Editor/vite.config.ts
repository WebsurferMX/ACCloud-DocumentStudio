import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// El editor se sirve desde la API en /editor/. En desarrollo (npm run dev),
// Vite reenvía /api a la API local.
export default defineConfig({
  base: '/editor/',
  plugins: [react()],
  build: {
    outDir: '../ACCloud.DocumentStudio.Api/wwwroot/editor',
    emptyOutDir: true,
    sourcemap: false
  },
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5176'
    }
  }
});
