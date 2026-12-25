import test from 'node:test';
import assert from 'node:assert/strict';
import {outlineRows,outlinePlan,setVisibility,visibleDepth,stepDepth} from '../desktop/outline.mjs';

function rowsFor(...items){
  return outlineRows(items.map(([level,textContent])=>({tagName:'H'+level,textContent})));
}
test('manual toggles report the visible state, ignoring hidden descendants',()=>{
  const rows=rowsFor([1,'A'],[2,'B'],[3,'C'],[1,'D'],[2,'E']);
  const state=(...entries)=>{
    setVisibility(rows,6,new Map(entries));
    return visibleDepth(rows,6,true);
  };
  assert.equal(state(['a',false]),null);
  assert.equal(state(['a',false],['d',false]),0);
  assert.equal(state(['a',true],['d',true]),6);
  assert.equal(state(['b',false]),null);
  const plan=outlinePlan(rows,true);
  assert.deepEqual(plan.steps,[0,2,6]);
  assert.equal(stepDepth(rows,null,1,plan),6);
  assert.equal(stepDepth(rows,6,1,plan),6);
  assert.equal(stepDepth(rows,0,-1,plan),0);
});
test('only the first unique root with children qualifies as a title',()=>{
  for(const levels of [[],[1],[1,2,1],[3,1,2],[2,3,2,4]]){
    const rows=rowsFor(...levels.map((level,i)=>[level,String(i)]));
    assert.equal(outlinePlan(rows,true).title,null);
  }
  for(const levels of [[1,2,3,2],[2,3,4,3],[1,3,5,3],[1,4,5,2]]){
    const rows=rowsFor(...levels.map((level,i)=>[level,String(i)]));
    const plan=outlinePlan(rows,true);
    assert.equal(plan.title,rows[0]);
    setVisibility(rows,0,new Map(),plan.title);
    assert.deepEqual(rows.filter(r=>r.visible).map(r=>r.slug),['0','1','3']);
    assert.equal(outlinePlan(rows,false).title,null);
    setVisibility(rows,0,new Map());
    assert.deepEqual(rows.filter(r=>r.visible).map(r=>r.slug),['0']);
  }
});
test('one title layer only, real wheel stops, and manual title folding',()=>{
  const rows=rowsFor([1,'A'],[2,'B'],[4,'C'],[6,'D']);
  const plan=outlinePlan(rows,true);
  assert.deepEqual(plan.steps,[0,4,6]);
  assert.equal(plan.first,2);
  setVisibility(rows,0,new Map(),plan.title);
  assert.deepEqual(rows.map(r=>r.visible),[true,true,false,false]);
  assert.equal(stepDepth(rows,0,1,plan),4);
  assert.equal(stepDepth(rows,6,-1,plan),4);
  setVisibility(rows,6,new Map([['b',false]]),plan.title);
  assert.equal(visibleDepth(rows,6,true,plan.title),0);
  setVisibility(rows,6,new Map([['a',false]]),plan.title);
  assert.equal(visibleDepth(rows,6,true,plan.title),-1);
  assert.equal(stepDepth(rows,-1,1,plan),0);
  assert.deepEqual(outlinePlan(rowsFor([1,'A'],[3,'B'],[3,'C']),true).steps,[6]);
});
test('outline preserves real heading levels and skips missing ancestors',()=>{
  const rows=rowsFor([2,'A'],[4,'B'],[6,'C'],[3,'D'],[1,'E'],[3,'F']);
  assert.deepEqual(rows.map(r=>r.parent?.slug),[undefined,'a','b','a',undefined,'e']);
  const show=(level,overrides=[])=>{
    setVisibility(rows,level,new Map(overrides));
    return rows.filter(r=>r.visible).map(r=>r.slug);
  };
  assert.deepEqual(show(0),['a','e']);
  assert.deepEqual(show(3),['a','d','e','f']);
  assert.deepEqual(show(0,[['a',true]]),['a','b','d','e']);
  assert.deepEqual(show(6,[['a',false]]),['a','e','f']);
  assert.deepEqual(show(6),['a','b','c','d','e','f']);
});
test('duplicate and multilingual headings keep unique fragment targets',()=>{
  const rows=rowsFor([1,'第一 章'],[2,'第一 章'],[3,'第一-章-1'],[2,'第一 章'],[1,'!']);
  assert.deepEqual(rows.map(r=>r.slug),['第一-章','第一-章-1','第一-章-1-1','第一-章-2','section']);
});
