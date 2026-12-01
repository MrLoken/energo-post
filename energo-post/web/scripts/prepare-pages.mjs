import {copyFile,writeFile} from 'node:fs/promises';
await copyFile('../contracts/openapi.json','dist/openapi.json');
await writeFile('dist/.nojekyll','');
console.log('GitHub Pages: static demo prepared in dist/');
