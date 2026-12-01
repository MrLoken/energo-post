import type { EnergyState, ImportReading } from '../domain/Energy';
export type {ImportReading,ImportReport} from '../domain/Energy';
/** Разбор CSV с кавычками, BOM и десятичной запятой; без исполнения формул. */
export function parseReadingsCSV(text:string,state:EnergyState):ImportReading[]{
  if(text.length>1_000_000)throw new Error('Файл больше 1 МБ. Разделите его на части.');
  const source=text.replace(/^\uFEFF/,'').replace(/\r\n/g,'\n');
  const delimiter=source.split('\n')[0].includes(';')?';':',';
  const rows:string[][]=[];let row:string[]=[],value='',quoted=false;
  for(let i=0;i<source.length;i++){
    const c=source[i];
    if(c==='"'){if(quoted&&source[i+1]==='"'){value+='"';i++;}else quoted=!quoted;}
    else if(!quoted&&(c===delimiter||c==='\n')){row.push(value.trim());value='';if(c==='\n'){if(row.some(Boolean))rows.push(row);row=[];}}
    else value+=c;
  }
  if(quoted)throw new Error('Незакрытые кавычки в CSV.');
  row.push(value.trim());if(row.some(Boolean))rows.push(row);
  const headers=rows.shift()?.map(s=>s.toLowerCase())||[];
  const at=(r:string[],k:string)=>r[headers.indexOf(k)]||'';
  if(!headers.includes('day')||!headers.includes('value')||!(headers.includes('register_id')||headers.includes('branch_code')&&headers.includes('resource')))throw new Error('Нужны столбцы register_id;day;value или branch_code;resource;day;value.');
  if(!rows.length||rows.length>500)throw new Error('Допустимо от 1 до 500 показаний.');
  const seen=new Set<string>();
  return rows.map((r,i)=>{
    const branch=state.branches.find(b=>b.code===at(r,'branch_code'));
    const matchingResources=state.catalog.filter(c=>c.kind==='resource'&&(c.name.toLowerCase()===at(r,'resource').toLowerCase()||c.id===at(r,'resource')));
    const resource=matchingResources.length===1?matchingResources[0]:undefined;
    const candidates=state.registers.filter(x=>x.branchId===branch?.id&&x.resourceId===resource?.id);
    const id=at(r,'register_id')||(candidates.length===1?candidates[0].id:'');
    const day=at(r,'day'),value=at(r,'value').replace(',','.');
    const fail=(message:string):never=>{throw new Error(`Строка ${i+2}: ${message}`);};
    if(!state.registers.some(x=>x.id===id))fail('регистр не найден или неоднозначен; укажите register_id.');
    if(!/^\d{4}-\d{2}-\d{2}$/.test(day)||!Number.isFinite(Date.parse(day+'T12:00:00Z'))||new Date(day+'T12:00:00Z').toISOString().slice(0,10)!==day)fail('дата должна быть в формате ГГГГ-ММ-ДД.');
    if(!/^(0|[1-9]\d{0,14})(\.\d{1,12})?$/.test(value))fail('нужно неотрицательное число без разделителей тысяч.');
    const key=id+'/'+day;if(seen.has(key))fail('дублируется регистр и дата.');seen.add(key);
    return {register_id:id,day,value};
  });
}
