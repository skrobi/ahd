import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

// Budowa do dist/ – zasoby wbudowane w PZL-EV.exe (src/PzlEv.csproj, WebAssets). Ścieżki względne,
// jeden plik JS i CSS (bez dzielenia na fragmenty) – WebView2 czyta je z pamięci exe.
export default defineConfig({
  plugins: [react()],
  base: './',
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    target: 'es2022',
    sourcemap: false,
    cssCodeSplit: false,
    chunkSizeWarningLimit: 1500,
    rollupOptions: { output: { inlineDynamicImports: true } },
  },
  server: { port: 5173, strictPort: true },
  test: { environment: 'node', include: ['src/**/*.test.ts'] },
});
