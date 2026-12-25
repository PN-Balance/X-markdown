import test from 'node:test';
import {execFileSync} from 'node:child_process';
import {existsSync,mkdtempSync,rmSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';

const compiler=join(process.env.SystemRoot??'', 'Microsoft.NET','Framework64','v4.0.30319','csc.exe');
const libraries=['Core','WinForms'].map(name=>join('build','app','Microsoft.Web.WebView2.'+name+'.dll'));
const ready=existsSync(compiler) && libraries.every(file=>existsSync(file));

test('Windows setup accepts an exited parent and distinguishes restart choices',{
  skip:existsSync(compiler)?false:'Requires Windows .NET Framework'
},()=>{
  const dir=mkdtempSync(join(tmpdir(),'xmarkdown-setup-'));
  try{
    const exe=join(dir,'XMarkdown.exe');
    execFileSync(compiler,['/nologo','/codepage:65001','/platform:x64','/main:SetupTests',
      '/out:'+exe,'/r:System.Web.Extensions.dll',join('desktop','UpdateSession.cs'),join('desktop','Setup.cs'),join('desktop','InstallWindow.cs'),join('desktop','MsiProgress.cs'),join('tests','SetupTests.cs')]);
    execFileSync(exe,[],{cwd:dir,timeout:15000});
  }finally{
    rmSync(dir,{recursive:true,force:true});
  }
});

test('signed updates, fallback, conflict detection, deferred install and cleanup',{
  skip:existsSync(compiler)?false:'Requires Windows .NET Framework'
},()=>{
  const dir=mkdtempSync(join(tmpdir(),'xmarkdown-updates-'));
  try{
    const exe=join(dir,'UpdateTests.exe');
    execFileSync(compiler,['/nologo','/codepage:65001','/platform:x64','/out:'+exe,
      '/r:System.Web.Extensions.dll','/r:System.Net.Http.dll',join('desktop','UpdateManager.cs'),join('tests','UpdateTests.cs')]);
    execFileSync(exe,[],{cwd:dir,timeout:15000,stdio:'inherit'});
  }finally{
    rmSync(dir,{recursive:true,force:true});
  }
});

test('Windows saves handle conflicts, deletion, read-only files and retries after unlocking',{
  skip:ready?false:'Requires .NET Framework and WebView2 assemblies in build/app'
},()=>{
  const dir=mkdtempSync(join(tmpdir(),'xmarkdown-test-'));
  try{
    const exe=join(dir,'DocumentFileTests.exe');
    execFileSync(compiler,['/nologo','/codepage:65001','/platform:x64','/main:DocumentFileTests',
      '/out:'+exe,'/r:System.Web.Extensions.dll',...libraries.map(file=>'/r:'+file),
      '/r:System.Net.Http.dll',join('desktop','EditorWindow.cs'),join('desktop','UpdateSession.cs'),join('desktop','UpdateManager.cs'),join('tests','DocumentFileTests.cs')]);
    execFileSync(exe,[],{cwd:dir,timeout:15000});
  }finally{
    rmSync(dir,{recursive:true,force:true});
  }
});
