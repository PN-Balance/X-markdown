export function headingSlug(text){
  return text.trim().toLowerCase().replace(/[^\p{L}\p{N}\p{M}_\s-]/gu,'').replace(/\s/g,'-');
}

// Attach skipped levels to the nearest preceding shallower heading.
export function outlineRows(headings){
  const stack=[],used=new Set(),counts=new Map();
  return headings.map(heading=>{
    const level=Number(heading.tagName[1]);
    while(stack.length && stack.at(-1).level>=level)stack.pop();
    const parent=stack.at(-1);
    const base=headingSlug(heading.textContent)||'section';
    let suffix=counts.get(base)||0;
    let slug=base;
    while(used.has(slug))slug=base+'-'+(++suffix);
    counts.set(base,suffix);
    used.add(slug);
    const row={heading,level,slug,parent,children:[]};
    parent?.children.push(row);
    stack.push(row);
    return row;
  });
}

export function outlinePlan(rows,autoTitle){
  // One root with descendants implies that it comes first and is uniquely shallowest.
  const title=autoTitle && rows.length>1 && rows.every(row=>row===rows[0] || row.parent)
    ? rows[0] : null;
  const levels=new Set();
  for(const row of rows){
    if(row.parent && row.parent!==title)levels.add(row.level);
  }
  const sorted=[...levels].sort((a,b)=>a-b);
  // The deepest level is already covered by "expand all".
  const steps=sorted.length?[0,...sorted.slice(0,-1),6]:[6];
  const first=title && title.children.every(child=>child.level===title.children[0].level)
    ? title.children[0].level : null;
  return {title,steps,first};
}

export function setVisibility(rows,depth,overrides,title=null){
  for(const row of rows){
    const parent=row.parent;
    row.visible=!parent || (parent.visible && (overrides.get(parent.slug)??(parent===title || row.level<=depth)));
    row.expanded=overrides.get(row.slug)??(row===title || row.children.some(child=>child.level<=depth));
  }
}

export function visibleDepth(rows,limit,manual,title=null){
  if(title && !title.expanded)return -1;
  if(!manual)return limit;
  const children=rows.filter(row=>row.parent && row.parent!==title);
  if(!children.length)return 6;
  if(children.every(row=>!row.visible))return 0;
  if(children.every(row=>row.visible))return 6;
  return null;
}

export function stepDepth(rows,current,direction,plan){
  const {steps,title}=plan;
  if(current===-1)return direction>0?steps[0]:-1;
  // From a mixed view, use the deepest visible branch as the starting point.
  if(current===null){
    current=rows.reduce((level,row)=>row.visible && row.parent && row.parent!==title?Math.max(level,row.level):level,0);
  }
  return direction>0 ? steps.find(level=>level>current)??6
    : steps.filter(level=>level<current).pop()??steps[0];
}

function depthPicker(button,showTo){
  const menu=document.getElementById('outlineMenu');
  const label=value=>value===-1?'仅文章标题':value===0?'全部收起':value===6?'全部展开':
    value===null?'部分展开':'展开至 H'+value;
  let items=[],signature='';
  function makeItem(value,first){
    const item=document.createElement('button');
    item.setAttribute('role','menuitemradio');
    item.tabIndex=-1;
    item.value=String(value);
    item.textContent=value===0 && first?'全部收起（至 H'+first+'）':label(value);
    item.onclick=()=>{
      showTo(value);
      menu.hidePopover();
      button.focus({preventScroll:true});
    };
    return item;
  }
  function position(){
    const rect=button.getBoundingClientRect();
    menu.style.left=rect.left+'px';
    menu.style.top=rect.bottom+5+'px';
    menu.style.minWidth=Math.max(164,rect.width)+'px';
    menu.style.maxHeight=Math.max(80,innerHeight-rect.bottom-14)+'px';
  }
  menu.addEventListener('beforetoggle',event=>{
    const open=event.newState==='open';
    button.setAttribute('aria-expanded',open);
    if(open)position();
  });
  menu.addEventListener('toggle',event=>{
    if(event.newState==='open'){
      const checked=items.find(item=>item.getAttribute('aria-checked')==='true');
      (checked??items[0]).focus();
    }
  });
  menu.addEventListener('keydown',event=>{
    const i=items.indexOf(document.activeElement);
    const index={ArrowDown:i+1,ArrowUp:i-1,Home:0,End:items.length-1}[event.key];
    if(event.key==='Tab'){menu.hidePopover();return;}
    if(index===undefined)return;
    event.preventDefault();
    items[Math.max(0,Math.min(items.length-1,index))].focus();
  });
  window.addEventListener('resize',()=>{if(menu.matches(':popover-open'))position();});
  return (value,{steps,first})=>{
    const key=steps.join(',')+':'+first;
    if(signature!==key){
      signature=key;
      items=steps.map(level=>makeItem(level,first));
      menu.replaceChildren(...items);
    }
    button.textContent=label(value);
    items.forEach(item=>item.setAttribute('aria-checked',item.value===String(value)));
  };
}

export function createOutline(nav,jump){
  const depth=document.getElementById('outlineDepth');
  const collapse=document.getElementById('collapseAll'),expand=document.getElementById('expandAll');
  const overrides=new Map();
  const autoTitle=document.getElementById('autoArticleTitle');
  let rows=[],limit=null,current=6,plan;
  const displayDepth=depthPicker(depth,showTo);
  function refresh(){
    const effective=plan.steps.filter(level=>level<=limit).pop()??plan.steps[0];
    setVisibility(rows,effective,overrides,plan.title);
    current=visibleDepth(rows,effective,overrides.size>0,plan.title);
    displayDepth(current,plan);
    collapse.disabled=plan.steps.length===1;
    depth.disabled=expand.disabled=collapse.disabled && current!==-1;
    for(const row of rows){
      row.element.hidden=!row.visible;
      if(row.toggle){
        row.toggle.setAttribute('aria-expanded',row.expanded);
        row.toggle.title=row.expanded?'收起此节':'展开此节';
        row.toggle.setAttribute('aria-label',row.toggle.title+'：'+row.heading.textContent);
      }
    }
  }
  function showTo(value){
    limit=value;overrides.clear();refresh();
  }
  collapse.onclick=()=>showTo(0);
  expand.onclick=()=>showTo(6);
  depth.addEventListener('wheel',event=>{
    if(depth.disabled || !event.deltaY || event.ctrlKey)return;
    event.preventDefault();
    const next=stepDepth(rows,current,Math.sign(event.deltaY),plan);
    if(current!==next)showTo(next);
  },{passive:false});
  function update(headings){
    rows=outlineRows(headings);
    plan=outlinePlan(rows,autoTitle.checked);
    if(limit===null && rows.length)limit=plan.title?0:6;
    const fragment=document.createDocumentFragment();
    const keys=new Set();
    for(const row of rows){
      const {heading,slug,level}=row;
      const line=row.element=document.createElement('div');
      line.className='outline-row';
      line.style.setProperty('--indent',level-1);
      if(row.children.length){
        keys.add(slug);
        const toggle=row.toggle=document.createElement('button');
        toggle.className='outline-branch';
        toggle.onclick=()=>{overrides.set(slug,!row.expanded);refresh();};
        line.append(toggle);
      }
      const button=document.createElement('button');
      button.className='outline-title';
      button.title=button.textContent=heading.textContent.trim()||'无标题';
      button.setAttribute('aria-label',level+' 级标题：'+button.title);
      button.onclick=()=>jump(heading);
      line.append(button);
      fragment.append(line);
    }
    for(const key of overrides.keys())if(!keys.has(key))overrides.delete(key);
    refresh();
    nav.replaceChildren(fragment);
    return rows;
  }
  autoTitle.addEventListener('change',()=>{overrides.clear();limit=null;});
  return {update,reset(){overrides.clear();limit=null;nav.scrollTop=0;}};
}
