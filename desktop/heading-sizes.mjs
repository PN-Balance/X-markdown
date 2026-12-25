const defaults=[220,185,155,135,120,110];
const clamp=value=>Math.max(100,Math.min(300,Math.round(value)));

export function headingPercent(raw,fallback){
  const text=String(raw??'').normalize('NFKC').trim().replace(/%$/,'').trim();
  if(!/^[+-]?(?:\d+\.?\d*|\.\d+)$/.test(text))return fallback;
  return clamp(Number(text));
}

function enableDrag(field,commit){
  let drag=null;
  field.addEventListener('pointerdown',event=>{
    if(event.button!==0 || !event.isPrimary)return;
    event.preventDefault();
    field.focus({preventScroll:true});
    field.setPointerCapture(event.pointerId);
    drag={id:event.pointerId,x:event.clientX,initial:commit(),moved:false};
  });
  field.addEventListener('pointermove',event=>{
    if(!drag || drag.id!==event.pointerId)return;
    const delta=event.clientX-drag.x;
    if(!drag.moved && Math.abs(delta)<3)return;
    drag.moved=true;
    const next=clamp(drag.initial+Math.round(delta/2));
    if(next!==Number(field.value))commit(next);
  });
  field.addEventListener('pointerup',event=>{
    if(drag?.id!==event.pointerId)return;
    if(!drag.moved)field.select();
    drag=null;
  });
  field.addEventListener('lostpointercapture',()=>{drag=null;});
}

export function installHeadingSizes(){
  const group=document.getElementById('headingSizes');
  const bodySize=document.getElementById('fontSize');
  const reset=document.getElementById('resetHeadings');
  const fields=defaults.map((initial,index)=>{
    const key='h'+(index+1);
    const label=document.createElement('label');
    const box=document.createElement('span');
    box.className='size-box';
    const field=document.createElement('input');
    const pixels=document.createElement('span');
    field.id=key+'Size';
    field.type='text';
    field.inputMode='numeric';
    field.autocomplete='off';
    field.title='点击输入或左右拖动调整，范围 100%–300%';
    field.setAttribute('aria-label',(index+1)+' 级标题字号百分比');
    field.setAttribute('role','spinbutton');
    field.setAttribute('aria-valuemin','100');
    field.setAttribute('aria-valuemax','300');
    let value=headingPercent(localStorage.getItem(field.id),initial);
    function apply(percent){
      document.documentElement.style.setProperty('--'+key+'-size',percent+'%');
      pixels.textContent=+(bodySize.value*percent/100).toFixed(1)+' px';
      field.setAttribute('aria-valuenow',percent);
    }
    function commit(next=headingPercent(field.value,value)){
      value=next;
      field.value=value;
      if(value===initial)localStorage.removeItem(field.id);
      else localStorage.setItem(field.id,value);
      apply(value);
      return value;
    }
    field.oninput=()=>apply(headingPercent(field.value,value));
    field.onblur=field.onchange=()=>commit();
    field.onkeydown=event=>{
      const step=event.shiftKey?5:1;
      const current=headingPercent(field.value,value);
      const next={ArrowUp:current+step,ArrowDown:current-step,Home:100,End:300,Enter:current,Escape:value}[event.key];
      if(next===undefined || event.isComposing)return;
      event.preventDefault();
      event.stopPropagation();
      commit(clamp(next));
      field.select();
    };
    enableDrag(field,commit);
    box.append(field);
    label.append(key.toUpperCase(),box,pixels);
    group.append(label);
    commit(value);
    return {apply:()=>apply(value),reset:()=>commit(initial)};
  });
  bodySize.addEventListener('input',()=>fields.forEach(field=>field.apply()));
  reset.onclick=()=>fields.forEach(field=>field.reset());
}
