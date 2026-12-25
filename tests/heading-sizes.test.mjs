import test from 'node:test';
import assert from 'node:assert/strict';
import {headingPercent} from '../desktop/heading-sizes.mjs';

test('heading input accepts whole percentages and clamps out-of-range numbers',()=>{
  for(const [text,expected] of [['187',187],[' ２３０％ ',230],['154.7',155],['310',300],['-50',100],['0',100],['9'.repeat(400),300]]){
    assert.equal(headingPercent(text,185),expected);
  }
});
test('blank or invalid input restores the previous valid percentage',()=>{
  for(const text of [null,'','  ','abc','15a','--1','NaN','Infinity','100px','%']){
    assert.equal(headingPercent(text,185),185);
  }
});
