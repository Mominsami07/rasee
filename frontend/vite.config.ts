import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'

const apiTarget = 'http://127.0.0.1:5080'

export default defineConfig({
  plugins: [vue(), tailwindcss()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: apiTarget, changeOrigin: false },
      '/health': { target: apiTarget, changeOrigin: false },
    },
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/__tests__/**/*.spec.ts'],
    // The token guard reads the CSS sources as raw text; Vitest stubs CSS imports otherwise.
    css: true,
    // Per-file isolation is kept; the difference is that a worker creates the jsdom environment once
    // and reuses it for the files it runs, instead of building it from scratch for every file (the
    // environment setup was 83% of the run time with the default pool).
    pool: 'vmThreads',
  },
})
