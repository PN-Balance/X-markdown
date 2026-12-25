import {CHECK_INTERVALS,RETRY_INTERVALS,intervalAt,resetForVersion,startupDelay} from './update-schedule.mjs';
const el=id=>document.getElementById(id);
const post=(action,extra={})=>chrome.webview.postMessage({action,...extra});
function formatSize(bytes){
  if(bytes<1024)return bytes+' B';
  return bytes<1048576?(bytes/1024).toFixed(1)+' KB':(bytes/1048576).toFixed(2)+' MB';
}

function downloadDetails(icon,action){
  const panel=el('downloadPanel'),cancel=el('cancelDownload'),prefs=el('prefs');
  let anchor;
  function close(){
    if(!anchor)return;
    anchor.setAttribute('aria-expanded','false');
    anchor=null;
    if(panel.matches(':popover-open'))panel.hidePopover();
  }
  function position(){
    if(!anchor)return;
    const rect=anchor.getBoundingClientRect();
    const {offsetWidth:w,offsetHeight:h}=panel;
    panel.style.left=Math.max(8,Math.min(innerWidth-w-8,rect.right-w))+'px';
    panel.style.top=Math.max(8,rect.bottom+h+16<innerHeight?rect.bottom+6:rect.top-h-6)+'px';
  }
  function toggle(button){
    if(button===anchor){close();return;}
    close();
    anchor=button;
    anchor.setAttribute('aria-expanded','true');
    (anchor===action?prefs:document.body).append(panel);
    panel.showPopover();
    position();
  }
  document.addEventListener('pointerdown',event=>{
    if(anchor && !panel.contains(event.target) && !anchor.contains(event.target))close();
  },true);
  document.addEventListener('keydown',event=>{
    if(!anchor || event.key!=='Escape')return;
    event.preventDefault();event.stopPropagation();
    anchor.focus({preventScroll:true});close();
  },true);
  prefs.addEventListener('close',close);
  prefs.addEventListener('scroll',close,true);
  window.addEventListener('resize',position);
  cancel.onclick=()=>{
    cancel.disabled=true;
    post('updateCancel');
  };
  return {toggle,close,update(data){
    el('transferTitle').textContent=(data.percent===100?'正在校验':'正在下载')+' V'+data.release.version;
    el('transferPercent').textContent=data.percent+'%';
    el('transferBar').value=data.percent;
    el('transferSize').textContent=formatSize(data.bytes)+' / '+formatSize(data.release.size);
    el('transferSpeed').textContent=data.speed?formatSize(data.speed)+'/s':'正在连接…';
    el('transferSource').textContent='来源 · '+data.mirror;
  }};
}
const messages={
  current:'已是最新版本',offline:'检查失败，请稍后重试',blocked:'更新包不一致，已停止更新',
  unsigned:'远程版本尚无签名清单，请查看仓库',checking:'正在检查更新…',idle:'尚未检查'
};

export function installUpdates(source){
  const icon=el('updateButton'),auto=el('autoUpdates'),check=el('checkUpdates');
  const action=el('updateAction'),skip=el('skipUpdate'),dialog=el('updateDialog');
  const details=downloadDetails(icon,action),notice=el('updateNotice');
  let noticeTimer;
  function hideNotice(){
    clearTimeout(noticeTimer);
    if(notice.matches(':popover-open'))notice.hidePopover();
  }
  function showFailure(){
    hideNotice();
    notice.textContent=state==='invalid'?'安装包校验失败，已阻止安装':'下载失败，点击更新按钮重试';
    notice.dataset.state=state;
    (el('prefs').open?el('prefs'):document.body).append(notice);
    notice.showPopover();
    noticeTimer=setTimeout(hideNotice,3000);
  }
  let state='restoring',release,percent=0,message='',manual=false,requested=false;
  let timer,notifyTimer,awaitingCheck=false,normalStage=0,retryStage=0;
  auto.checked=localStorage.autoUpdates!=='off';
  resetForVersion(localStorage,el('appVersion').textContent.trim());
  const timestamp=()=>Number(localStorage.lastUpdateCheck)||0;
  const lastAttempt=()=>Math.max(Number(localStorage.lastUpdateAttempt)||0,timestamp());
  const muted=()=>release && localStorage.skippedVersion===release.version;
  function quiet(){icon.classList.remove('announce');clearTimeout(notifyTimer);}
  icon.addEventListener('pointerenter',quiet);
  icon.addEventListener('focus',quiet);
  function display(){
    const busy=['checking','downloading','restoring'].includes(state);
    const ready=state==='ready',loading=state==='downloading';
    const failed=state==='retry'||state==='invalid';
    const show=release && (failed || ready || loading || state==='available');
    icon.hidden=!show || muted() || (!loading && !ready && !failed && !auto.checked);
    icon.dataset.state=state;
    check.disabled=busy;
    action.hidden=!show;
    for(const button of [icon,action]){
      if(loading)button.setAttribute('aria-controls','downloadPanel');
      else{button.removeAttribute('aria-controls');button.removeAttribute('aria-expanded');}
    }
    skip.hidden=!show || loading || ready;
    skip.textContent=muted()?'恢复提醒':'跳过此版本';
    action.textContent=ready?'查看更新':loading?'查看进度':failed?'重新下载':'下载更新';
    let status=message || messages[state];
    if(show){
      const v='V'+release.version;
      const hint=ready?'待安装，点击查看':loading?'正在下载 '+percent+'%':
        state==='invalid'?'安装包校验失败，点击重试':state==='retry'?'下载失败，点击重试':'发现新版本，点击下载';
      icon.title=v+' · '+hint;
      icon.setAttribute('aria-label',icon.title);
      status=message || (loading?hint:ready?v+' 待安装':muted()?'已跳过 '+v:'发现新版本 '+v);
      el('updateProgress').setAttribute('stroke-dashoffset',100-percent);
      if(!icon.hidden && state==='available' && localStorage.notifiedVersion!==release.version){
        localStorage.notifiedVersion=release.version;
        if(!matchMedia('(prefers-reduced-motion: reduce)').matches && !icon.matches(':hover')){
          icon.classList.add('announce');
          notifyTimer=setTimeout(quiet,5000);
        }
      }
    }
    if(state!=='available'||icon.hidden)quiet();
    if(state==='idle' && timestamp())status='上次检查 '+new Date(timestamp()).toLocaleString();
    el('updateStatus').textContent=status||'正在读取版本信息…';
    el('updateStatus').title=timestamp()?'上次检查 '+new Date(timestamp()).toLocaleString():'';
  }
  function scheduleStartup(){
    clearTimeout(timer);
    if(!auto.checked)return;
    timer=setTimeout(()=>checkNow(false),startupDelay(lastAttempt(),Date.now()));
  }
  function scheduleNormal(){
    clearTimeout(timer);
    if(!auto.checked)return;
    const delay=intervalAt(normalStage,CHECK_INTERVALS);
    normalStage=Math.min(normalStage+1,CHECK_INTERVALS.length-1);
    timer=setTimeout(()=>checkNow(false),delay);
  }
  function scheduleRetry(){
    clearTimeout(timer);
    if(!auto.checked)return;
    const delay=intervalAt(retryStage,RETRY_INTERVALS);
    retryStage=Math.min(retryStage+1,RETRY_INTERVALS.length-1);
    timer=setTimeout(()=>checkNow(false),delay);
  }
  function checkNow(byUser){
    if(!byUser && !auto.checked)return;
    if(check.disabled || dialog.open){
      if(!byUser)timer=setTimeout(()=>checkNow(false),60000);
      return;
    }
    clearTimeout(timer);
    manual=byUser;awaitingCheck=true;
    state='checking';message='';display();
    post('updateCheck');
  }
  auto.onchange=()=>{
    localStorage.autoUpdates=auto.checked?'on':'off';
    display();scheduleStartup();
  };
  check.onclick=()=>checkNow(true);
  skip.onclick=()=>{
    if(muted())localStorage.removeItem('skippedVersion');
    else {localStorage.skippedVersion=release.version;state='available';message='';hideNotice();}
    display();
  };
  function promptInstall(){
    if(dialog.open || state!=='ready')return;
    el('updateSummary').textContent='V'+el('appVersion').textContent+' → V'+release.version+
      '　·　'+release.releaseDate+'　·　'+formatSize(release.size);
    el('updateNotes').replaceChildren(...release.changes.map(text=>{
      const li=document.createElement('li');li.textContent=text;return li;
    }));
    dialog.showModal();
  }
  icon.onclick=action.onclick=event=>{
    if(state==='downloading'){details.toggle(event.currentTarget);return;}
    if(state==='ready'){promptInstall();return;}
    if(!['retry','invalid','available'].includes(state))return;
    hideNotice();
    el('cancelDownload').disabled=false;
    details.update({release,bytes:0,speed:0,percent:0,mirror:'正在连接…'});
    localStorage.removeItem('skippedVersion');
    clearTimeout(timer);
    requested=true;state='downloading';message='';percent=0;display();
    post('updateDownload');
  };
  el('closeUpdate').onclick=el('laterUpdate').onclick=()=>dialog.close();
  el('discardUpdate').onclick=()=>{
    localStorage.skippedVersion=release.version;
    dialog.close();state='available';message='';display();post('updateDiscard');
  };
  el('installUpdate').onclick=()=>{
    dialog.close();
    if(el('prefs').open)el('prefs').close();
    post('updateInstall',{text:source.value});
  };
  chrome.webview.addEventListener('message',({data})=>{
    if(data.action!=='updateState')return;
    const restored=state==='restoring';
    state=data.state;release=data.release;percent=data.percent;message=data.message||'';
    if(state==='downloading')details.update(data);
    else details.close();
    if(data.date)el('releaseDate').textContent=data.date;
    if(awaitingCheck){
      localStorage.lastUpdateAttempt=Date.now();
      awaitingCheck=false;
    }
    if(data.checkedOk)localStorage.lastUpdateCheck=Date.now();
    if(manual && data.checkedOk && muted())localStorage.removeItem('skippedVersion');
    display();
    if(restored || data.finished){
      if(state==='retry'||state==='invalid')showFailure();
      if(requested && state==='ready')promptInstall();
      requested=false;manual=false;
      if(restored)scheduleStartup();
      else if(data.checkedOk){retryStage=0;scheduleNormal();}
      else if(state==='offline'||state==='blocked')scheduleRetry();
      else scheduleNormal();
    }
  });
  const history=el('historyDialog');
  el('closeHistory').onclick=()=>history.close();
  el('showHistory').onclick=async()=>{
    const content=el('historyBody');
    history.showModal();
    if(content.childElementCount)return;
    try{
      const response=await fetch('CHANGELOG.md');
      if(!response.ok)throw Error();
      for(const line of (await response.text()).split(/\r?\n/)){
        const type=line.startsWith('## ')?'h3':line.startsWith('- ')?'p':
          /^\d{4}-\d{2}-\d{2}$/.test(line)?'time':line==='开发中'?'small':null;
        if(!type)continue;
        const row=document.createElement(type);
        row.textContent=line.replace(/^## /,'');content.append(row);
      }
    }catch{content.textContent='无法读取本地更新日志';}
  };
  display();
  post('updateRestore');
}
