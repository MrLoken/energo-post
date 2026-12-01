import fs from 'node:fs';
import path from 'node:path';
import ts from 'typescript';

const root = path.resolve('src');
const allowed = {
  domain: ['domain'],
  application: ['domain', 'application'],
  infrastructure: ['domain', 'application', 'infrastructure'],
  presentation: ['domain', 'application', 'presentation'],
  app: ['domain', 'application', 'infrastructure', 'presentation', 'app']
};
const files = [];
function walk(dir) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const filename = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(filename);
    else if (/\.tsx?$/.test(filename)) files.push(filename);
  }
}
walk(root);
let checked = 0;
for (const filename of files) {
  const layer = path.relative(root, filename).split(path.sep)[0];
  if (layer === 'main.tsx') continue; // Bootstrap is a composition root.
  if (!allowed[layer]) throw new Error(`Unknown layer: ${filename}`);
  const source = ts.createSourceFile(filename, fs.readFileSync(filename, 'utf8'), ts.ScriptTarget.Latest, true);
  function inspect(node) {
    let moduleName;
    if ((ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) && node.moduleSpecifier && ts.isStringLiteral(node.moduleSpecifier)) moduleName = node.moduleSpecifier.text;
    if (ts.isCallExpression(node) && node.expression.kind === ts.SyntaxKind.ImportKeyword) {
      if (node.arguments.length !== 1 || !ts.isStringLiteral(node.arguments[0])) throw new Error(`Non-static import: ${filename}`);
      moduleName = node.arguments[0].text;
    }
    if (moduleName) {
      checked++;
      if (!moduleName.startsWith('.')) {
        if (['domain', 'application'].includes(layer)) throw new Error(`External dependency in ${layer}: ${moduleName}`);
      } else {
        const target = ts.resolveModuleName(moduleName, filename, { moduleResolution: ts.ModuleResolutionKind.Bundler }, ts.sys).resolvedModule;
        if (target) {
          const targetLayer = path.relative(root, target.resolvedFileName).split(path.sep)[0];
          if (!allowed[layer].includes(targetLayer)) throw new Error(`${layer} -> ${targetLayer}: ${filename}`);
        }
      }
    }
    if (['domain', 'application', 'presentation'].includes(layer) && ts.isCallExpression(node) && ts.isIdentifier(node.expression) && node.expression.text === 'fetch') throw new Error(`HTTP outside adapter: ${filename}`);
    ts.forEachChild(node, inspect);
  }
  inspect(source);
}
console.log(`Frontend architecture passed: ${files.length} source files, ${checked} imports.`);
