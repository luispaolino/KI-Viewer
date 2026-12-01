// npm install --prefix glb-viewer, then node tools/build-glb-viewer.cjs.
// The checked-in bundle lets the normal .NET build run without Node/npm.
const fs=require('fs'),path=require('path');
const root=path.resolve(__dirname,'..');
const moduleRoot=path.join(root,'glb-viewer/node_modules');
const esbuild=require(path.join(moduleRoot,'esbuild'));
const bundled=esbuild.buildSync({entryPoints:[path.join(root,'glb-viewer/main.js')],bundle:true,write:false,minify:true,
  format:'iife',target:['chrome110','edge110','firefox115'],nodePaths:[moduleRoot],legalComments:'inline'}).outputFiles[0].text;
// Source-only branding: no title sprite or other ROM-derived image is embedded.
const icon='data:image/svg+xml,'+encodeURIComponent(fs.readFileSync(path.join(root,'glb-viewer/icon.svg'),'utf8'));
const template=fs.readFileSync(path.join(root,'glb-viewer/index.template.html'),'utf8');
const html=template.replaceAll('__ICON__',icon).replace('__CSS__',()=>fs.readFileSync(path.join(root,'glb-viewer/viewer.css'),'utf8'))
  .replace('__JS__',()=>bundled.replace(/<\/script/gi,'<\\/script'));
const output=path.join(root,'glb-viewer/GLBViewer.html');fs.writeFileSync(output,html);
const license=fs.readFileSync(path.join(moduleRoot,'three/LICENSE'),'utf8');
fs.writeFileSync(path.join(root,'glb-viewer/THREE-LICENSE.txt'),license);
console.log('Built offline GLB viewer: '+fs.statSync(output).size+' bytes');
