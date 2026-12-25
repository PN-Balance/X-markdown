import test from 'node:test';
import assert from 'node:assert/strict';
import MarkdownIt from 'markdown-it';
import katex from 'katex';
import math from '../desktop/math.mjs';

const parser=new MarkdownIt('commonmark').use(math);
function formulas(text){
  return parser.parse(text,{}).flatMap(t=>t.children??[t])
    .filter(t=>t.type==='formula').map(t=>[t.block,t.content]);
}

test('prices and escaped dollars stay literal',()=>{
  for(const text of ['cost $5 and $10','价格 $5.50 至 $10.00','$5–$10','\\$5 and \\$10']){
    assert.deepEqual(formulas(text),[]);
  }
  assert.equal(parser.render('cost $5 and $10'),'<p>cost $5 and $10</p>\n');
});
test('prices, inline math, escaped dollar and display math can coexist',()=>{
  assert.deepEqual(formulas('花 $5 买 $10 的书，$2+3=5$，$a+\\$b$，$$x$$'),
    [[false,'2+3=5'],[false,'a+\\$b'],[true,'x']]);
});
test('multiline blocks preserve blank lines, matrices and alignment',()=>{
  for(const body of ['a+b\n\n=c',String.raw`\begin{bmatrix}1 & 2 \\ 3 & 4\end{bmatrix}`,
    String.raw`\begin{aligned}
a&=b\\
c&=d
\end{aligned}`]){
    const result=formulas('before\n$$\n'+body+'\n$$\nafter');
    assert.deepEqual(result,[[true,body]]);
    assert.match(katex.renderToString(result[0][1],{displayMode:true}),/katex-display/);
  }
});
test('quotes and lists support display math',()=>{
  for(const text of ['> $$\n> x\n> $$','- $$\n  x\n  $$'])
    assert.deepEqual(formulas(text),[[true,'x']]);
});
test('code, unclosed delimiters and escaped HTML',()=>{
  for(const text of ['~~~\n$$\nx\n$$\n~~~','`$x$`','$$\nx','$x','$$x$'])
    assert.deepEqual(formulas(text),[]);
  assert.match(parser.render('$x<y$'),/x&lt;y/);
});
