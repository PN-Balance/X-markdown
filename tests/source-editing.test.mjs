import test from 'node:test';
import assert from 'node:assert/strict';
import {indent,surround,installSourceEditing} from '../desktop/source-editing.mjs';

function apply(value,edit){
  const {from,to,text,start,end}=edit;
  const result=value.slice(0,from)+text+value.slice(to);
  return {value:result,start,end,selected:result.slice(start,end)};
}

test('Tab inserts a literal tab and Shift+Tab removes one indentation level',()=>{
  assert.deepEqual(apply('abc',indent('abc',1,1,false)),{value:'a\tbc',start:2,end:2,selected:''});
  for(const prefix of [' ','  ','   ','    ','\t']){
    const value=prefix+'字';
    assert.deepEqual(apply(value,indent(value,1,1,true)),{value:'字',start:0,end:0,selected:''});
  }
  assert.equal(indent('abc',2,2,true),null);
  assert.equal(apply('     a',indent('     a',5,5,true)).value,' a');
});

test('Block indentation preserves partial selections, empty lines and the following line',()=>{
  const partial='abc\n    def';
  assert.equal(apply(partial,indent(partial,0,5,true)).selected,'abc\n');
  const value='abc\n\n  def\nghi';
  for(const end of [2,5,8,10,11,value.length]){
    const edited=apply(value,indent(value,1,end,false));
    assert.equal(edited.value,end<=2?'\tabc\n\n  def\nghi':end<=5?'\tabc\n\t\n  def\nghi':
      end<=11?'\tabc\n\t\n\t  def\nghi':'\tabc\n\t\n\t  def\n\tghi');
    assert.deepEqual(apply(edited.value,indent(edited.value,edited.start,edited.end,true)),
      {value,start:1,end,selected:value.slice(1,end)});
  }
});

test('Wrapping keeps the original text selected for nested punctuation and bold',()=>{
  const value='x中文🌱\n文字y',end=value.length-1;
  const first=apply(value,surround(value,1,end,'*'));
  const second=apply(first.value,surround(first.value,first.start,first.end,'*'));
  assert.equal(second.value,'x**中文🌱\n文字**y');
  assert.equal(second.selected,'中文🌱\n文字');
  assert.deepEqual(apply(value,surround(value,1,end,'**')),second);
  for(const [left,right] of ['()','[]','{}','（）','【】','“”','《》','""','__','~~']){
    const result=apply(value,surround(value,1,end,left));
    assert.equal(result.value,'x'+left+second.selected+right+'y');
  }
  assert.equal(surround(value,0,0,'('),null);
  assert.equal(surround(value,0,1,'a'),null);
});

test('Bundled Markdown delimiters and full-width IME punctuation preserve selected text',()=>{
  for(const [marker,expected] of [
    ['****','**文**'],['**','**文**'],['***','***文***'],['～～','~~文~~'],['~~~~','~~文~~'],
    ['＿＿','__文__'],['```','```文```'],['$$','$$文$$'],['＊','*文*'],['（）','（文）'],['[]()','[文]()']
  ]){
    const result=apply('a文b',surround('a文b',1,2,marker));
    assert.equal(result.value,'a'+expected+'b');
    assert.equal(result.selected,'文');
  }
  for(const other of ['中文','text','**text**','a*','＊a','~*',' ',null])
    assert.equal(surround('abc',0,2,other),null);
});

test('Typing a Markdown pair, IME commit, paste and disabled wrapping',t=>{
  const handlers={},wrap={checked:true};
  const source={
    value:'a示例b',selectionStart:1,selectionEnd:3,selectionDirection:'backward',
    addEventListener(type,fn){handlers[type]=fn;},
    setSelectionRange(start,end,direction){
      this.selectionStart=start;this.selectionEnd=end;this.selectionDirection=direction;
    }
  };
  globalThis.document={execCommand(command,ui,text){
    assert.equal(command,'insertText');
    source.value=source.value.slice(0,source.selectionStart)+text+source.value.slice(source.selectionEnd);
    return true;
  }};
  t.after(()=>{delete globalThis.document;});
  const send=(type,props={})=>{
    const event={cancelable:true,preventDefault(){this.defaultPrevented=true;},...props};
    handlers[type](event);
    return !!event.defaultPrevented;
  };
  installSourceEditing(source,wrap);
  assert.ok(send('keydown',{key:'*'}));
  assert.ok(send('keydown',{key:'*'}));
  assert.equal(source.value,'a**示例**b');
  assert.equal(send('keydown',{key:'*',ctrlKey:true}),false);
  assert.equal(send('keydown',{key:'*',isComposing:true}),false);
  send('compositionstart');
  source.value='a**～**b';
  source.setSelectionRange(4,4,'forward');
  send('compositionend',{data:'～'});
  assert.equal(source.value,'a**~示例~**b');
  assert.equal(source.selectionDirection,'backward');
  assert.ok(send('paste',{clipboardData:{getData:()=>'~~~~'}}));
  assert.equal(source.value,'a**~~~示例~~~**b');
  send('compositionstart');
  source.value='a**~~~中文~~~**b';
  send('compositionend',{data:'中文'});
  assert.equal(source.value,'a**~~~中文~~~**b');
  wrap.checked=false;
  assert.equal(send('keydown',{key:'~'}),false);
  assert.equal(send('beforeinput',{inputType:'insertText',data:'**'}),false);
});
