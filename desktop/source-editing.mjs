const pairs=new Map([
  ['(',')'],['[',']'],['{','}'],['<','>'],['（','）'],['【','】'],['《','》'],['〈','〉'],
  ['「','」'],['『','』'],['“','”'],['‘','’'],['"', '"'],["'","'"],
  ['*','*'],['**','**'],['_','_'],['~','~'],['`','`']
]);

export function surround(value,start,end,key){
  const close=pairs.get(key);
  if(!close || start===end)return null;
  return {from:start,to:end,text:key+value.slice(start,end)+close,
    start:start+key.length,end:end+key.length};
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

function applyEdit(source,edit){
  if(!edit)return;
  const {from,to,text,start,end}=edit;
  const direction=source.selectionDirection;
  source.setSelectionRange(from,to,direction);
  // WebView2 records native text edits in its undo history and emits input.
  if(!document.execCommand('insertText',false,text)){
    source.setRangeText(text,from,to,'end');
    source.dispatchEvent(new Event('input',{bubbles:true}));
  }
  source.setSelectionRange(start,end,direction);
}

export function installSourceEditing(source,wrap){
  let escapeTab=false;
  source.addEventListener('blur',()=>{escapeTab=false;});
  source.addEventListener('keydown',event=>{
    const leave=escapeTab;
    escapeTab=event.key==='Escape' && !event.isComposing;
    if(event.key!=='Tab' || leave || event.defaultPrevented || event.isComposing ||
      event.ctrlKey || event.altKey || event.metaKey || source.readOnly)return;
    event.preventDefault();
    applyEdit(source,indent(source.value,source.selectionStart,source.selectionEnd,event.shiftKey));
  });
  source.addEventListener('beforeinput',event=>{
    if(!wrap.checked || event.defaultPrevented || !event.cancelable || event.isComposing ||
      event.inputType!=='insertText' || source.readOnly || source.selectionStart===source.selectionEnd)return;
    const edit=surround(source.value,source.selectionStart,source.selectionEnd,event.data);
    if(!edit)return;
    event.preventDefault();
    applyEdit(source,edit);
  });
}
