import {version,releaseDate} from './version.mjs';
import {build} from 'esbuild';
import fs from 'node:fs';
const app=process.argv.includes('--isolated')?'build/preview-app':'build/app';
const ui=app+'/ui';
fs.mkdirSync(ui+'/fonts',{recursive:true});
for(const file of ['editor','highlight']){
  await build({entryPoints:['desktop/'+file+'.js'],bundle:true,minify:true,outfile:ui+'/'+file+'.js'});
}
if(releaseDate!==null && (!/^\d{4}-\d{2}-\d{2}$/.test(releaseDate) ||
  new Date(releaseDate).toISOString().slice(0,10)!==releaseDate))throw Error('Invalid release date');
const notes=fs.readFileSync('CHANGELOG.md','utf8').split(/^## /m).find(section=>section.split(/[\s（]/)[0]===version);
const changes=notes?.split(/\r?\n/).filter(line=>line.startsWith('- ')).map(line=>line.slice(2));
if(!changes?.length)throw Error('Missing release notes for '+version);
fs.writeFileSync('build/release.json',JSON.stringify({version,releaseDate,changes}));
fs.copyFileSync('CHANGELOG.md',ui+'/CHANGELOG.md');
const html=fs.readFileSync('desktop/index.template.html','utf8').replace('{{VERSION}}',version)
  .replace('{{RELEASE_DATE}}',releaseDate||'尚未发布');
fs.copyFileSync('desktop/appearance.css',ui+'/appearance.css');
fs.copyFileSync('desktop/resizer.js',ui+'/resizer.js');

fs.writeFileSync(ui+'/index.html',html);
for(const [src,dst] of [
  ['mermaid/dist/mermaid.min.js','mermaid.js'],['katex/dist/katex.min.js','katex.js'],
  ['katex/dist/katex.min.css','katex.css'],['highlight.js/styles/github-dark.min.css','highlight.css']
])fs.copyFileSync('node_modules/'+src,ui+'/'+dst);
for(const font of fs.readdirSync('node_modules/katex/dist/fonts').filter(x=>x.endsWith('.woff2')))
  fs.copyFileSync('node_modules/katex/dist/fonts/'+font,ui+'/fonts/'+font);
const notices=[];
for(const entry of fs.readdirSync('node_modules',{withFileTypes:true})){
  if(!entry.isDirectory())continue;
  const dirs=entry.name.startsWith('@')?fs.readdirSync('node_modules/'+entry.name).map(x=>entry.name+'/'+x):[entry.name];
  for(const dir of dirs){
    const path='node_modules/'+dir;
    for(const f of fs.readdirSync(path).filter(x=>/^(license|notice|copying)(\.|$)/i.test(x))){
      if(fs.statSync(path+'/'+f).isFile())notices.push(dir+'\n'+fs.readFileSync(path+'/'+f,'utf8'));
    }
  }
}
fs.writeFileSync(app+'/ThirdPartyNotices.txt',notices.join('\n\n'));

