export default function math(parser){
  parser.block.ruler.before('lheading','display_math',(state,start,end,silent)=>{
    const line=n=>state.src.slice(state.bMarks[n]+state.tShift[n],state.eMarks[n]).trimEnd();
    if(line(start)!=='$$')return false;
    let close=start+1;
    while(close<end && line(close)!=='$$'){
      if(!state.isEmpty(close) && state.sCount[close]<state.blkIndent)return false;
      close++;
    }
    if(close===end || state.sCount[close]<state.blkIndent)return false;
    if(silent)return true;
    const token=state.push('formula','div',0);
    token.block=true;
    token.map=[start,close+1];
    token.content=state.getLines(start+1,close,state.blkIndent,false);
    state.line=close+1;
    return true;
  },{alt:['paragraph','reference','blockquote']});
  parser.inline.ruler.before('escape','math',(state,silent)=>{
    const {src,pos:start,posMax}=state;
    if(src[start]!=='$')return false;
    const display=src.startsWith('$$',start);
    const width=display?2:1, body=start+width;
    // Keep prices literal. A single delimiter must touch the formula,
    // and a dollar directly before a digit cannot close it.
    if(!display && (/\s/.test(src[body]) || src[start-1]==='$'))return false;
    let end=body;
    while(end<posMax){
      if(src[end]==='\\'){end+=2;continue;}
      if(src[end]==='$' && (!display || src[end+1]==='$'))break;
      end++;
    }
    if(end===body || end+width>posMax)return false;
    if(!display && (/\s/.test(src[end-1]) || /[\d$]/.test(src[end+1])))return false;
    if(!silent){
      const token=state.push('formula','span',0);
      token.content=src.slice(body,end);
      token.block=display;
    }
    state.pos=end+width;
    return true;
  });
  parser.renderer.rules.formula=(tokens,i)=>'<span class="formula" data-block="'+tokens[i].block+'">'+parser.utils.escapeHtml(tokens[i].content)+'</span>';
}
