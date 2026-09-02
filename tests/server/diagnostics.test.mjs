import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';
const source = fs.readFileSync(new URL('../../deploy/feedback-google-apps-script/Diagnostics.gs', import.meta.url), 'utf8');
const routing = fs.readFileSync(new URL('../../deploy/feedback-google-apps-script/Code.gs', import.meta.url), 'utf8');
const headers = ['Получено UTC','Диагностический код','Версия','Платформа','Пакет','День события UTC','Вид','Режим','Граней','Выпало','Выбрано','Компонент','Код ошибки','Уровень','Тип сбоя','Количество'];
const sample = (overrides={}) => ({kind:'dice',mode:0,sides:20,face:1,selected:true,component:'',code:0,severity:'',fault:'',count:1,...overrides});
const payload = () => ({type:'diagnostics',schema:1,batchId:'abcdefabcdefabcdefabcdefabcdefab',installationId:'123456781234123412341234567890ab',version:'1.6.0',platform:'Windows-x64',day:new Date().toISOString().slice(0,10),samples:[sample()]});
function environment() {
  const rows = [headers.slice()]; const properties = {DIAGNOSTICS_SPREADSHEET_ID:'private-test-sheet'}; const cache = {};
  let locked = false; let failFlush = false;
  const sheet = {
    getLastRow: () => rows.length,
    getMaxRows: () => 100001,
    getParent: () => ({getSheetByName:()=>null}),
    getRange: (row,col,height=1,width=1) => ({
      getValues: () => rows.slice(row-1,row-1+height).map(r=>r.slice(col-1,col-1+width)),
      getValue: () => rows[row-1][col-1],
      setNumberFormat: () => {},
      setValues: values => { assert.equal(values.length,height); values.forEach((v,i)=> { assert.equal(v.length,width); rows[row-1+i]=v.slice(); }); },
      createTextFinder: value => ({matchEntireCell: () => ({findNext: () => {
        const index = rows.findIndex((r,i)=>i>=row-1 && r[col-1]===value);
        return index<0 ? null : {getRow:()=>index+1};
      }})}),
    }),
    deleteRows: (row,count) => rows.splice(row-1,count),
  };
  const ctx = vm.createContext({console:{error:()=>{}},
    PropertiesService:{getScriptProperties:()=>({getProperty:key=>properties[key]??null,setProperties:values=>Object.assign(properties,values)})},
    SpreadsheetApp:{openById:id=>{assert.equal(id,'private-test-sheet');return {getSheetByName:name=>{assert.equal(name,'Данные');return sheet;}};},flush:()=>{if(failFlush)throw Error('lost response');}},
    CacheService:{getScriptCache:()=>({get:key=>cache[key]??null,put:(key,value)=>{cache[key]=value;}})},
    LockService:{getScriptLock:()=>({tryLock:()=>{if(locked)return false;locked=true;return true;},waitLock:()=>{locked=true;},releaseLock:()=>{locked=false;}})},
    ContentService:{MimeType:{JSON:'json'},createTextOutput:text=>({text,setMimeType(){return this;}})},
  });
  vm.runInContext(routing+'\n'+source,ctx);
  return {ctx,rows,properties,cache,setLocked:value=>{locked=value;},setFailFlush:value=>{failFlush=value;},accept:d=>JSON.parse(ctx.acceptDiagnostics_(d).text)};
}

test('valid batch writes one marker and sanitized dice row',()=>{
  const env=environment(), data=payload(); const ack=env.accept(data);
  assert.equal(ack.ok,true); assert.equal(ack.batchId,data.batchId); assert.equal(env.rows.length,3);
  assert.equal(env.rows[1][6],'batch'); assert.equal(env.rows[2][6],'dice'); assert.equal(env.rows[2][15],1);
});
test('retry same ID never doubles counters, including lost ack after write',()=>{
  const env=environment(),data=payload();env.setFailFlush(true);
  assert.equal(env.accept(data).ok,false);assert.equal(env.rows.length,3);env.setFailFlush(false);
  assert.equal(env.accept(data).ok,true);assert.equal(env.rows.length,3);
  assert.equal(env.accept(data).ok,true);assert.equal(env.rows.length,3);
});
test('same batch ID with other installation is rejected',()=>{
  const env=environment(),data=payload();env.accept(data);data.installationId='aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa';
  assert.equal(env.accept(data).ok,false);assert.equal(env.rows.length,3);
});
for(const [name,change] of [
  ['extra private field',d=>{d.email='private@example.test';}],
  ['extra field in sample',d=>{d.samples[0].message='private';}],
  ['formula injection',d=>{d.version='=IMPORTXML("private")';}],
  ['zero ID',d=>{d.installationId='0'.repeat(32);}],
  ['unknown platform',d=>{d.platform='private device name';}],
  ['bad face',d=>{d.samples[0].face=21;}],
  ['noninteger count',d=>{d.samples[0].count=1.1;}],
  ['huge count',d=>{d.samples[0].count=1000001;}],
  ['empty samples',d=>{d.samples=[];}],
  ['too many samples',d=>{d.samples=Array.from({length:129},()=>sample());}],
  ['old date',d=>{d.day='2000-01-01';}],
  ['invalid date',d=>{d.day='2026-02-31';}],
  ['future date',d=>{d.day='2999-01-01';}],
  ['unknown schema',d=>{d.schema=2;}],
]) test('rejects '+name+' before writing',()=>{const env=environment(),d=payload();change(d);assert.equal(env.accept(d).ok,false);assert.equal(env.rows.length,1);});

test('sanitized errors accepted, arbitrary exception text rejected',()=>{
  const env=environment(),d=payload();
  d.samples=[sample({kind:'error',mode:0,sides:0,face:0,selected:false,component:'RPGCharacterManager.Test',code:25,severity:'Error',fault:'network'})];
  assert.equal(env.accept(d).ok,true);d.batchId='bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb';d.samples[0].fault='private stack';
  assert.equal(env.accept(d).ok,false);
});
test('rate limit and lock return retryable failure without data mutation',()=>{
  const env=environment();env.setLocked(true);assert.equal(env.accept(payload()).error,'busy');env.setLocked(false);
  env.properties.DIAGNOSTICS_RATE_DAY=new Date().toISOString().slice(0,10);env.properties.DIAGNOSTICS_RATE_COUNT='2000';
  assert.equal(env.accept(payload()).error,'rate_limited');assert.equal(env.rows.length,1);
});
test('retention removes only old data, never header or current data',()=>{
  const env=environment();env.rows.push(['2000-01-01'],['2000-01-02'],[new Date().toISOString().slice(0,10)]);
  env.ctx.purgeOldDiagnostics();assert.equal(env.rows.length,2);assert.deepEqual(env.rows[0],headers);
});
test('retention also works after owner sorts rows',()=>{
  const env=environment(),today=new Date().toISOString().slice(0,10);
  env.rows.push([today],['2000-01-01'],[today],['2000-01-02']);env.ctx.purgeOldDiagnostics();
  assert.equal(env.rows.length,3);assert.equal(env.rows[1][0],today);assert.equal(env.rows[2][0],today);
});
test('public GET does not expose sheet ID or diagnostic records',()=>{
  const env=environment();env.accept(payload());const text=env.ctx.doGet().text;
  assert.doesNotMatch(text,/private-test-sheet|12345678|samples|rows/);assert.equal(JSON.parse(text).diagnosticsSchema,1);
});
test('POST routes diagnostics and rejects oversized requests',()=>{
  const env=environment();let result=JSON.parse(env.ctx.doPost({postData:{contents:JSON.stringify(payload())}}).text);assert.equal(result.ok,true);
  result=JSON.parse(env.ctx.doPost({postData:{contents:' '.repeat(65537)}}).text);assert.equal(result.ok,false);
});
