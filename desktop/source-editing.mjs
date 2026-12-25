const pairs=new Map([
  ['(',')'],['[',']'],['{','}'],['<','>'],['（','）'],['【','】'],['《','》'],['〈','〉'],
  ['「','」'],['『','』'],['“','”'],['‘','’'],['"', '"'],["'","'"],
  ['［','］'],['｛','｝'],['〔','〕'],['〖','〗']
]);

export function surround(value,start,end,key){
  if(start===end || !key || key.length>6)return null;
  let open=key,close=pairs.get(key);
  // An IME can commit a full-width marker or both halves in one operation.
  if(!close){
    if(key==='[]()'){open='[';close=']()';}
    else if(key.length===2 && pairs.get(key[0])===key[1]){
      open=key[0];close=key[1];
    }else{
      const marker=key.normalize('NFKC');
      if(!/^([*_~`$])\1{0,3}$/.test(marker) && !/^(\*{6}|_{6}|`{6})$/.test(marker))return null;
      open=close=marker.length>=4?marker.slice(0,marker.length/2):marker;
    }
  }
  return {from:start,to:end,text:open+value.slice(start,end)+close,
    start:start+open.length,end:end+open.length};
}

export function indent(value,start,end,outdent){
  if(start===end && !outdent)
    return {from:start,to:end,text:'\t',start:start+1,end:start+1};
  const from=start===0?0:value.lastIndexOf('\n',start-1)+1;
  // A selection ending at column zero leaves the next line untouched.
  const to=end>start && value[end-1]==='\n'?end-1:end;
  const lineEnd=value.indexOf('\n',to);
  const limit=lineEnd<0?value.length:lineEnd;
  const block=value.slice(from,limit);
  let nextStart=start,nextEnd=end;
  const text=block.replace(/^(?:\t| {1,4})?/gm,(prefix,index)=>{
    // An endpoint inside the removed whitespace stops at its own line start.
    const offset=from+index;
    if(index===0)nextStart+=outdent?-Math.min(prefix.length,start-offset):1;
    nextEnd+=outdent?-Math.min(prefix.length,end-offset):1;
    return outdent?'':'\t'+prefix;
  });
  if(text===block)return null;
  return {from,to:limit,text,start:nextStart,end:nextEnd};
}

function applyEdit(source,edit,direction=source.selectionDirection){
  if(!edit)return;
  const {from,to,text,start,end}=edit;
  source.setSelectionRange(from,to,direction);
  // WebView2 records native text edits in its undo history and emits input.
  if(!document.execCommand('insertText',false,text)){
    source.setRangeText(text,from,to,'end');
    source.dispatchEvent(new Event('input',{bubbles:true}));
  }
  source.setSelectionRange(start,end,direction);
}

export function installSourceEditing(source,wrap){
  let escapeTab=false,composition=null;
  function wrapInput(event,key){
    if(!wrap.checked || event.defaultPrevented || !event.cancelable || source.readOnly ||
      source.selectionStart===source.selectionEnd)return;
    const edit=surround(source.value,source.selectionStart,source.selectionEnd,key);
    if(!edit)return;
    event.preventDefault();
    applyEdit(source,edit);
  }
  source.addEventListener('blur',()=>{escapeTab=false;composition=null;});
  // WebView2's IME composition replaces the selection before a cancellable
  // insertText event is available. Only rewrite an exact marker commit.
  source.addEventListener('compositionstart',()=>{
    const {selectionStart:start,selectionEnd:end,selectionDirection:direction}=source;
    composition=wrap.checked && start!==end?{value:source.value,start,end,direction}:null;
  });
  source.addEventListener('compositionend',event=>{
    const saved=composition;
    composition=null;
    if(!saved || !wrap.checked || source.readOnly)return;
    const {value,start,end,direction}=saved;
    const edit=surround(value,start,end,event.data);
    if(!edit || source.value!==value.slice(0,start)+event.data+value.slice(end))return;
    applyEdit(source,{...edit,to:start+event.data.length},direction);
  });
  source.addEventListener('keydown',event=>{
    const leave=escapeTab;
    escapeTab=event.key==='Escape' && !event.isComposing;
    if(event.defaultPrevented || event.isComposing || composition || event.ctrlKey || event.altKey || event.metaKey || source.readOnly)return;
    if(event.key!=='Tab'){
      // Handle physical Markdown keys before WebView2 replaces the selection.
      if(/^[*_~`$]$/.test(event.key))wrapInput(event,event.key);
      return;
    }
    if(leave)return;
    event.preventDefault();
    applyEdit(source,indent(source.value,source.selectionStart,source.selectionEnd,event.shiftKey));
  });
  source.addEventListener('beforeinput',event=>{
    if(!event.isComposing && event.inputType==='insertText')wrapInput(event,event.data);
  });
  source.addEventListener('paste',event=>{
    if(!event.isComposing && wrap.checked && source.selectionStart!==source.selectionEnd)
      wrapInput(event,event.clipboardData?.getData('text/plain'));
  });
}
