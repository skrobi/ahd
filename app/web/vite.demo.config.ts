import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Podgląd do akceptacji (demo.html): budowa do dist-demo/, potem scripts/inline-demo.mjs skleja jeden plik HTML.
export default defineConfig({
  plugins: [react()],
  base: './',
  build: {
    outDir: 'dist-demo',
    emptyOutDir: true,
    target: 'es2022',
    cssCodeSplit: false,
    rollupOptions: { input: 'demo.html', output: { inlineDynamicImports: true } },
  },
});
