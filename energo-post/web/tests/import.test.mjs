import {test} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import ts from 'typescript';
const source=fs.readFileSync(new URL('../src/application/ReadingImport.ts',import.meta.url),'utf8');
const javascript=ts.transpileModule(source,{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.ES2022}}).outputText;
const {parseReadingsCSV}=await import('data:text/javascript;base64,'+Buffer.from(javascript).toString('base64'));
const state={branches:[{id:'branch',code:'101000'}],catalog:[{id:'electric',kind:'resource',name:'Электроэнергия'}],registers:[{id:'register',branchId:'branch',resourceId:'electric'}]};
test('CSV accepts BOM, quoted fields, decimal comma and human-readable branch/resource',()=>{
 assert.deepEqual(parseReadingsCSV('\uFEFFbranch_code;resource;day;value\r\n101000;"Электроэнергия";2026-10-01;"123,456"\r\n',state),[{register_id:'register',day:'2026-10-01',value:'123.456'}]);
});
test('CSV rejects impossible dates, duplicate observations, negative values and unclosed quotes before any upload',()=>{
 for(const body of ['register;2026-02-30;1','register;2026-10-01;-1','register;2026-10-01;1\nregister;2026-10-01;2','register;2026-10-01;"123'])assert.throws(()=>parseReadingsCSV('register_id;day;value\n'+body,state));
});
test('ambiguous resources and registers require explicit register identity',()=>{
 assert.throws(()=>parseReadingsCSV('branch_code;resource;day;value\n101000;Электроэнергия;2026-10-01;1',{...state,catalog:[...state.catalog,{id:'otherResource',kind:'resource',name:'Электроэнергия'}]}),/неоднозначен/);
 assert.throws(()=>parseReadingsCSV('branch_code;resource;day;value\n101000;Электроэнергия;2026-10-01;1',{...state,registers:[...state.registers,{id:'other',branchId:'branch',resourceId:'electric'}]}),/неоднозначен/);
});
