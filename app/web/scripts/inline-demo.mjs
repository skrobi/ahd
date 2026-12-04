// Skleja dist-demo/demo.html z jego JS i CSS w jeden plik dist-demo/pzl-ev-podglad.html (do otwarcia bez serwera).
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const dir = 'dist-demo';
let html = readFileSync(join(dir, 'demo.html'), 'utf8');
html = html.replace(/<script type="module" crossorigin src="\.\/([^"]+)"><\/script>/, (_, file) => {
  const js = readFileSync(join(dir, file), 'utf8').replace(/<\/script/gi, '<\\/script');
  return `<script type="module">${js}</script>`;
});
html = html.replace(/<link rel="stylesheet" crossorigin href="\.\/([^"]+)">/, (_, file) => `<style>${readFileSync(join(dir, file), 'utf8')}</style>`);
writeFileSync(join(dir, 'pzl-ev-podglad.html'), html);
console.log(`${dir}/pzl-ev-podglad.html: ${Math.round(html.length / 1024)} KB`);
