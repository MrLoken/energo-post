'use strict';
const root=document.querySelector('#root'), dialog=document.querySelector('#dialog');
const nf=new Intl.NumberFormat('ru-RU',{maximumFractionDigits:1});
const fmt=v=>nf.format(v), rub=v=>fmt(Math.round(v))+' ₽';
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const dateStr=s=>new Date(s+'T12:00:00').toLocaleDateString('ru-RU',{day:'numeric',month:'short',year:'numeric'}).replace(' г.','');
const monthName=(s,short=false)=>{const t=new Date(s+'-01T12:00:00').toLocaleDateString('ru-RU',{month:short?'short':'long',...(!short&&{year:'numeric'})}).replace(' г.','');return t[0].toUpperCase()+t.slice(1)};
const prev=m=>{const [y,n]=m.split('-').map(Number);return n===1?(y-1)+'-12':y+'-'+String(n-1).padStart(2,'0')};
const paths={grid:'<rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/>',building:'<path d="M3 21h18M5 21V5l10-2v18m0-13h4v13M8 8h3m-3 4h3m-3 4h3"/>',meter:'<path d="M4 19a10 10 0 1 1 16 0zM12 14l5-5M6 13h1m4-6v1"/>',calendar:'<rect x="3" y="5" width="18" height="16" rx="3"/><path d="M7 3v4m10-4v4M3 10h18"/>',chart:'<path d="M3 4v17h18M6 15l5-5 4 3 6-8"/>',book:'<path d="M3 4h6q3 0 3 3v14q-1-3-4-3H3zm18 0h-6q-3 0-3 3v14q1-3 4-3h5z"/>',leaf:'<path d="M20 3C9 3 3 7 5 15s16 6 15-12zM4 21l11-12"/>',bolt:'<path d="M13 2 4 14h7l-1 8 10-13h-7z"/>',bell:'<path d="M4 17h16l-2-3V9a6 6 0 0 0-12 0v5zm6 3q2 3 4 0"/>',chev:'<path d="m8 10 4 4 4-4"/>',right:'<path d="m9 6 6 6-6 6"/>',wallet:'<rect x="3" y="5" width="18" height="15" rx="3"/><path d="M16 11h5v4h-5zM5 5l11-3"/>',warning:'<path d="m10 4-8 14q-1 2 2 2h16q3 0 2-2L14 4q-2-3-4 0zM12 8v5m0 3v.5"/>',area:'<path d="M3 9V3h6m6 0h6v6m0 6v6h-6m-6 0H3v-6M8 16l8-8m-4 0h4v4"/>',drop:'<path d="M12 2C10 7 4 11 5 16a7 7 0 0 0 14 0c1-5-5-9-7-14z"/>',flame:'<path d="M13 2c1 7 7 8 7 14a8 8 0 0 1-16 0c0-4 3-6 5-9 0 5 2 6 3 5 2-2 1-7 1-10z"/>',heat:'<path d="M6 3c-5 6 5 7 0 13m6-13c-5 6 5 7 0 13m6-13c-5 6 5 7 0 13M3 20h18"/>',menu:'<path d="M3 6h18M3 12h18M3 18h18"/>',plus:'<path d="M12 5v14M5 12h14"/>',download:'<path d="M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5"/>',pin:'<path d="M19 10c0 6-7 12-7 12S5 16 5 10a7 7 0 1 1 14 0z"/><circle cx="12" cy="10" r="2"/>',clock:'<circle cx="12" cy="12" r="9"/><path d="M12 6v6l4 2"/>',check:'<path d="m4 12 5 5L20 6"/>',close:'<path d="m6 6 12 12M18 6 6 18"/>',search:'<circle cx="10" cy="10" r="6"/><path d="m15 15 5 5"/>',sliders:'<path d="M4 6h16M4 17h16"/><circle cx="9" cy="6" r="2" fill="currentColor"/><circle cx="16" cy="17" r="2" fill="currentColor"/>',clipboard:'<rect x="5" y="5" width="14" height="16" rx="2"/><rect x="9" y="3" width="6" height="4" rx="1"/>',trend:'<path d="m3 17 6-6 4 3 7-8m-6 0h6v6"/>',user:'<circle cx="12" cy="8" r="3"/><path d="M5 21a7 7 0 0 1 14 0"/>'};
function icon(k,n=20){return '<svg aria-hidden="true" width="'+n+'" height="'+n+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round">'+(paths[k]||paths.grid)+'</svg>'}
const nav={overview:['Обзор сети','grid'],branches:['Отделения','building'],readings:['Показания','meter'],tasks:['График работ','calendar'],analytics:['Аналитика','chart'],catalog:['Справочники','book']};
const colors=['#168468','#89c596','#efb45d','#7f9bd4','#ae83c4'];
let S,month,view,period2,branchId=0,region='',type='',query='',scope=0,resource=0,workMonth,workDay='',catalogKind='type',visibleRows=40,scenario=50,readResource=0,readBranch=0;
const $=s=>document.querySelector(s);
const cats=k=>S.catalog.filter(c=>c.kind===k), cat=id=>S.catalog.find(x=>x.id===+id), branch=id=>S.branches.find(x=>x.id===+id), can=k=>S.roles[S.role].access.includes(k);
const rights=k=>can(k)||(k==='complete'&&can('task'));
const cap=(s)=>s.charAt(0).toUpperCase()+s.slice(1);
const opts=(pairs,value)=>pairs.map(([v,n])=>'<option value="'+esc(v)+'" '+(String(value)===String(v)?'selected':'')+'>'+esc(n)+'</option>').join('');
const optsCats=(k,v)=>opts(cats(k).map(x=>[x.id,x.name]),v);
const branchOpts=v=>opts(S.branches.map(b=>[b.id,b.code+' · '+b.city]),v);
const select=(id,options,label)=>'<select aria-label="'+label+'" id="'+id+'">'+options+'</select>';
const button=(label,act,ico='',cls='btn')=>'<button class="'+cls+'" data-act="'+esc(act)+'">'+(ico?icon(ico,17):'')+esc(label)+'</button>';
const empty=t=>'<p class="empty">'+esc(t)+'</p>';
const scopeRows=(m,b=0)=>(S.monthly[m]||[]).filter(r=>!+b||r.branch_id===+b);
const sum=(rows,key)=>rows.reduce((s,r)=>s+r[key],0);
function anomalies(m,b=0){
  const before=scopeRows(prev(m),b);
  return scopeRows(m,b).flatMap(r=>{
    const p=before.find(x=>x.branch_id===r.branch_id&&x.resource_id===r.resource_id);
    if(!p?.complete||!r.complete||p.volume<=0||r.volume<=p.volume*1.2)return [];
    return [{...r,base:p.volume,change:(r.volume/p.volume-1)*100,excess:r.volume-p.volume,effect:(r.volume-p.volume)*r.cost/r.volume}];
  }).sort((a,b)=>b.effect-a.effect);
}
function comparable(m,b=0){
  const rows=scopeRows(m,b),old=scopeRows(prev(m),b);
  return rows.length&&old.length===rows.length&&rows.every(r=>r.complete&&old.some(p=>p.complete&&p.branch_id===r.branch_id&&p.resource_id===r.resource_id))&&sum(old,'cost')>0?(sum(rows,'cost')/sum(old,'cost')-1)*100:null;
}
async function api(path,data){
  const res=await fetch('/api/'+path,data===undefined?{}:{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(data)});
  const j=await res.json(); if(!res.ok)throw Object.assign(new Error(j.error||'Ошибка запроса'),{status:res.status});return j;
}
async function load(){try{S=await api('state')}catch(e){if(e.status!==401)throw e;await api('session',{role:'admin'});S=await api('state')}}
function toast(msg){const el=$('#toast');el.textContent=msg;el.classList.add('show');clearTimeout(toast.t);toast.t=setTimeout(()=>el.classList.remove('show'),3200)}
function route(){let [v,id]=decodeURI(location.hash.slice(1)).split('/');view=nav[v]?v:'overview';branchId=view==='branches'&&branch(+id)?+id:0;render();window.scrollTo(0,0)}
function go(v){if(location.hash==='#'+v)route();else location.hash=v}
function shell(main){
  const user=S.roles[S.role],alerts=S.tasks.filter(t=>!t.done&&t.day<=S.today).length;
  return '<div class="layout"><aside id="side"><a class="brand" href="#overview"><img src="/logo.svg" alt=""><span>Энергоконтроль<small>Почтовая сеть</small></span></a><div class="nav-heading">Рабочее пространство</div><nav>'+Object.entries(nav).map(([k,[n,i]],index)=>(index===5?'<div class="nav-heading divider">Управление</div>':'')+'<a href="#'+k+'" '+(view===k?'class="active" aria-current="page"':'')+'>'+icon(i)+'<span>'+n+'</span></a>').join('')+'</nav><div class="side-bottom"><button data-act="roles" class="profile"><span class="avatar">'+esc(user.name.split(' ').map(n=>n[0]).join(''))+'</span><span>'+esc(user.name)+'<small>'+esc(user.label)+'</small></span>'+icon('chev',15)+'</button></div></aside><button class="backdrop" data-act="menu" aria-label="Закрыть меню"></button><main><header><div class="crumb"><button class="icon-btn menu" data-act="menu" aria-label="Меню">'+icon('menu')+'</button>Рабочее пространство '+icon('right',14)+' <b>'+nav[view][0]+'</b></div><div class="top-right"><span class="data-label"><i></i>Демоданные</span><span class="head-line"></span><button class="icon-btn bell" data-act="alerts" aria-label="Напоминания">'+icon('bell')+(alerts?'<i></i>':'')+'</button></div></header><div class="content">'+main+'</div></main></div>';
}
const periodSelect=()=>'<label class="period">'+icon('calendar',17)+select('month',opts(S.months.map(m=>[m,monthName(m)]),month),'Отчётный месяц')+'</label>';
function heading(title,sub,action=''){return '<div class="page-heading"><div><h1>'+esc(title)+'</h1><p>'+esc(sub)+'</p></div><div class="actions">'+action+'</div></div>'}
function tile(title,value,foot,ico,tone=''){return '<article class="kpi"><div class="k-top"><span>'+title+'</span><b class="ico '+tone+'">'+icon(ico,18)+'</b></div><strong>'+value+'</strong><div class="k-foot">'+foot+'</div></article>'}
function graph(){
  const series=S.months.filter(m=>m<=month).slice(0,6).reverse().map(m=>({m,v:sum(scopeRows(m,scope).filter(r=>!resource||r.resource_id===resource),'cost')}));
  if(!series.length)return empty('За период нет данных');
  const max=Math.max(1000,...series.map(x=>x.v))*1.10,step=Math.max(1000,Math.ceil(max/3/1000)*1000),high=step*3;
  const x=i=>60+i*540/Math.max(series.length-1,1),y=v=>141-v/high*118;
  const pts=series.map((s,i)=>[x(i),y(s.v)]);
  const line=pts.map(([a,b],i)=>i?'C '+(pts[i-1][0]+(a-pts[i-1][0])*.46)+' '+pts[i-1][1]+', '+(a-(a-pts[i-1][0])*.46)+' '+b+', '+a+' '+b:'M '+a+' '+b).join(' ');
  return '<svg class="plot" viewBox="0 0 630 177" role="img" aria-label="Расходы по месяцам в тысячах рублей"><defs><linearGradient id="fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#5bb697" stop-opacity=".38"/><stop offset="100%" stop-color="#5bb697" stop-opacity=".02"/></linearGradient></defs>'+[0,1,2,3].map(i=>'<text x="48" y="'+(y(i*step)+4)+'" text-anchor="end">'+fmt(i*step/1000)+'</text><path class="grid" d="M58 '+y(i*step)+'H606"/>').join('')+'<path fill="url(#fill)" d="'+line+' L '+pts.at(-1)[0]+' 141 H60 Z"/><path d="'+line+'" fill="none" stroke="#198566" stroke-width="3"/>'+series.map((d,i)=>'<g><circle cx="'+x(i)+'" cy="'+y(d.v)+'" r="4" fill="white" stroke="#198566" stroke-width="2"><title>'+monthName(d.m)+' · '+rub(d.v)+'</title></circle><text x="'+x(i)+'" y="168" text-anchor="middle">'+monthName(d.m,true)+'</text></g>').join('')+'</svg>';
}
function chartPanel(){return '<article class="panel"><div class="panel-head"><div><h2>Динамика расходов</h2><p>Стоимость ресурсов, тыс. ₽</p></div>'+select('chart-resource',opts([[0,'Все ресурсы'],...cats('resource').map(c=>[c.id,c.name])],resource),'Ресурс графика')+'</div>'+graph()+'</article>'}
function mix(){
  const rows=scopeRows(month,scope),total=sum(rows,'cost'),items=cats('resource').map((r,i)=>({...r,c:colors[i%colors.length],v:sum(rows.filter(x=>x.resource_id===r.id),'cost')})).filter(x=>x.v);
  let start=0;const stops=items.map(item=>{const from=start;start+=100*item.v/total;return item.c+' '+from+'% '+start+'%'}).join(',');
  return '<article class="panel"><div class="panel-head"><div><h2>Структура расходов</h2><p>Доли ресурсов за период</p></div></div><div class="mix"><div class="donut" style="background:'+(stops?'conic-gradient('+stops+')':'#e2e9e6')+'"><div><b>'+items.length+'</b><small>ресурсов</small></div></div><div class="legend">'+items.map(i=>'<div><i style="background:'+i.c+'"></i><span>'+esc(i.name)+'</span><b>'+fmt(i.v/total*100)+'%</b></div>').join('')+'</div></div></article>';
}
const advice=(a)=>({'Электроэнергия':'Проверить освещение и оборудование после закрытия','Тепло':'Проверить настройки теплового узла','Вода':'Проверить сантехнику и ночной расход воды','Газ':'Проверить график работы отопления'}[cat(a.resource_id).name]||'Сверить показания и режим работы');
function networkTable(bs,limit=false){
  if(!bs.length)return empty('По этим условиям отделений нет');
  const a=anomalies(month);
  return '<div class="table-scroll"><table><thead><tr><th>Отделение</th><th>Регион</th><th>Площадь</th><th class="num">Расходы</th><th>Потребление</th></tr></thead><tbody>'+bs.slice(0,limit?4:bs.length).map(b=>{
    const al=a.some(x=>x.branch_id===b.id),rs=scopeRows(month,b.id),prior=scopeRows(prev(month),b.id),comparable=rs.length&&rs.every(r=>r.complete&&prior.some(p=>p.complete&&p.resource_id===r.resource_id&&p.volume>0));
    return '<tr><td><a class="branch-link" href="#branches/'+b.id+'"><i>'+icon('building',18)+'</i><span>ОПС '+esc(b.code)+'<small>'+esc(b.city)+'</small></span></a></td><td>'+esc(b.region)+'</td><td>'+fmt(b.area)+' м²</td><td class="num">'+(rs.length?rub(sum(rs,'cost')):'—')+'</td><td><span class="pill '+(al?'warn':'')+'">'+(al?'Перерасход':(comparable?'В норме':rs.length?'Нет базы':'Нет данных'))+'</span></td></tr>'}).join('')+'</tbody></table></div>';
}
function overview(){
  scope=0;
  const a=anomalies(month),rows=scopeRows(month),cost=sum(rows,'cost'),diff=comparable(month),active=new Set(rows.map(r=>r.branch_id)),area=S.branches.filter(b=>active.has(b.id)).reduce((s,b)=>s+b.area,0);
  const foot=diff===null?'Нет сопоставимого месяца':'<span class="delta '+(diff>0?'up':'')+'">'+(diff>0?'+':'')+fmt(diff)+'%</span> к прошлому месяцу';
  return heading('Обзор сети','Энергопотребление и эксплуатация почтовых отделений',periodSelect())+
  '<section class="hero"><div class="hero-photo"></div><div class="hero-info"><div class="hero-tag">'+icon('leaf',15)+' Потенциал экономии</div><div class="hero-value">'+rub(sum(a,'effect'))+'<small> / мес.</small></div><p>При возврате расхода к уровню прошлого месяца</p>'+button('Посмотреть рекомендации','recommend','','hero-btn')+'</div></section>'+
  '<div class="metrics">'+tile('Расходы сети',rub(cost),foot,'wallet')+tile('Стоимость на м²',area?fmt(cost/area)+' ₽':'—','По площади отделений с показаниями','area','blue')+tile('Отделения с перерасходом',new Set(a.map(x=>x.branch_id)).size+' <em>/ '+active.size+'</em>','Рост потребления более чем на 20%','warning','amber')+'</div>'+
  '<div class="charts">'+chartPanel()+mix()+'</div><section class="panel table-panel"><div class="panel-head"><div><h2>Отделения сети <span class="count">'+S.branches.length+'</span></h2><p>Показатели за выбранный месяц</p></div><a class="text-link" href="#branches">Все отделения</a></div>'+networkTable(S.branches,true)+'</section>';
}
function branchesPage(){
  if(branchId)return detail(branch(branchId));
  const bs=S.branches.filter(b=>(!region||region===b.region)&&(!type||+type===b.type_id)&&[b.code,b.city,b.address,b.person].join(' ').toLowerCase().includes(query.toLowerCase()));
  return heading('Отделения','Реестр объектов почтовой сети',can('branch')?button('Добавить отделение','branch-new','plus','btn primary'):'')+'<section class="panel"><div class="filters"><label class="search">'+icon('search',18)+'<input id="search" placeholder="Индекс, город или адрес" value="'+esc(query)+'"></label>'+select('region',opts([['','Все регионы'],...Array.from(new Set(S.branches.map(b=>b.region))).map(s=>[s,s])],region),'Регион')+select('type',opts([['','Все типы'],...cats('type').map(c=>[c.id,c.name])],type),'Тип отделения')+periodSelect()+'</div>'+networkTable(bs)+'</section>';
}
function detail(b){
  const rows=scopeRows(month,b.id);
  const fields=[['Площадь',fmt(b.area)+' м²'],['Этажность',b.floors],['Режим работы',b.hours],['Ответственный',b.person],['Посетителей в месяц',fmt(b.visitors)],['Тип отделения',cat(b.type_id).name],['Оборудование',b.equipment.map(id=>cat(id)?.name).join(', ')||'—'],...Object.entries(b.params).map(([id,val])=>[cat(id)?.name,val])];
  return '<a class="back" href="#branches">‹ Реестр отделений</a>'+heading('ОПС '+b.code,b.city+', '+b.address,(can('branch')?button('Редактировать','branch-edit','sliders'):'')+periodSelect())+'<section class="panel branch-detail">'+(b.photo?'<img class="branch-photo" src="'+esc(b.photo)+'" alt="Фасад отделения">':'')+'<div class="facts">'+fields.map(([k,v])=>'<div><small>'+esc(k)+'</small><b>'+esc(v)+'</b></div>').join('')+'</div></section><div class="panel"><div class="panel-head"><h2>Расход ресурсов</h2>'+button('Сравнить периоды','branch-analysis','chart')+'</div>'+resourceTable(rows,b)+'</div><div class="panel"><div class="panel-head"><h2>Работы отделения</h2>'+(can('task')?button('Назначить работу','task-new','plus'):'')+'</div>'+taskTable(S.tasks.filter(t=>t.branch_id===b.id))+'</div>';
}
function resourceTable(rows,b){
  return rows.length?'<div class="table-scroll"><table><thead><tr><th>Ресурс</th><th>Потребление</th><th>На м²</th><th>На посетителя</th><th class="num">Стоимость</th></tr></thead><tbody>'+rows.map(r=>{const c=cat(r.resource_id),unit=esc(c.unit);return '<tr><td>'+esc(c.name)+'</td><td>'+fmt(r.volume)+' '+unit+'</td><td>'+decimal(r.volume/b.area)+' '+unit+'</td><td>'+(b.visitors?decimal(r.volume/b.visitors)+' '+unit:'—')+'</td><td class="num">'+rub(r.cost)+'</td></tr>'}).join('')+'</tbody></table></div>':empty('За выбранный месяц показаний нет');
}
const decimal=v=>v.toLocaleString('ru-RU',{maximumFractionDigits:4});
function readingPage(){
  const rs=S.readings.filter(r=>(!readBranch||r.branch_id===readBranch)&&(!readResource||r.resource_id===readResource)&&r.day.startsWith(month));
  return heading('Показания счётчиков','Журнал ввода, потребления и начислений',
  (can('reading')?button('Импорт CSV','import','clipboard')+button('Внести показание','reading-new','plus','btn primary'):''))
  +'<section class="panel"><div class="filters">'+select('read-branch',opts([[0,'Все отделения']],readBranch)+branchOpts(readBranch),'Отделение')+select('read-resource',opts([[0,'Все ресурсы']],readResource)+optsCats('resource',readResource),'Ресурс')+periodSelect()+button('Скачать CSV','export','download')+'</div>'+(!rs.length?empty('Нет показаний по выбранным условиям'):'<div class="table-scroll"><table><thead><tr><th>Дата</th><th>Отделение</th><th>Ресурс</th><th class="num">Показание</th><th class="num">Расход</th><th class="num">Тариф, ₽</th><th class="num">Сумма</th></tr></thead><tbody>'+rs.slice(0,visibleRows).map(r=>{const b=branch(r.branch_id),c=cat(r.resource_id);return '<tr><td>'+dateStr(r.day)+'</td><td><a href="#branches/'+b.id+'">ОПС '+esc(b.code)+'</a></td><td>'+esc(c.name)+'<small>'+esc(c.unit)+'</small></td><td class="num">'+decimal(r.value)+'</td><td class="num">'+(r.usage===null?'База':decimal(r.usage))+'</td><td class="num">'+decimal(r.rate)+'</td><td class="num">'+(r.cost===null?'—':rub(r.cost))+'</td></tr>'}).join('')+'</tbody></table></div>')+(rs.length>visibleRows?button('Показать ещё','more'):'')+'</section>';
}
function taskStatus(t){return t.done?['Выполнено','']:t.day<S.today?['Просрочено','warn']:t.day===S.today?['Сегодня','blue']:['Запланировано','neutral']}
function taskTable(tasks){
  return !tasks.length?empty('На этот период работ нет'):'<div class="table-scroll"><table><thead><tr><th>Работа и отделение</th><th>Срок</th><th>Исполнитель</th><th>Статус</th><th></th></tr></thead><tbody>'+tasks.map(t=>{const [label,cl]=taskStatus(t),b=branch(t.branch_id);return '<tr><td><b>'+esc(cat(t.work_id).name)+'</b><small>ОПС '+esc(b.code)+' · '+esc(b.city)+'</small>'+(t.note?'<small>'+esc(t.note)+'</small>':'')+'</td><td>'+dateStr(t.day)+'</td><td>'+esc(t.person)+'</td><td><span class="pill '+cl+'">'+label+'</span>'+(t.finished?'<small>'+dateStr(t.finished)+'</small>':'')+'</td><td>'+(!t.done&&rights('complete')?button('Завершить','done-'+t.id,'check','btn small'):'')+'</td></tr>'}).join('')+'</tbody></table></div>';
}
function tasksPage(){
  const tasks=S.tasks.filter(t=>t.day.startsWith(workMonth)),[y,m]=workMonth.split('-').map(Number),n=new Date(y,m,0).getDate(),offset=(new Date(y,m-1,1).getDay()+6)%7;
  return heading('График работ','Плановые работы и журнал выполнения',can('task')?button('Назначить работу','task-new','plus','btn primary'):'')+'<section class="panel"><div class="panel-head"><h2>'+monthName(workMonth)+'</h2><input id="work-month" aria-label="Месяц календаря" type="month" value="'+workMonth+'"></div><div class="calendar">'+['Пн','Вт','Ср','Чт','Пт','Сб','Вс'].map(d=>'<b>'+d+'</b>').join('')+'<span></span>'.repeat(offset)+Array.from({length:n},(_,i)=>{const d=workMonth+'-'+String(i+1).padStart(2,'0'),ts=tasks.filter(t=>t.day===d);return '<button class="'+(workDay===d?'chosen ':'')+(d===S.today?'today':'')+'" data-act="day-'+d+'"><span>'+(i+1)+'</span>'+(ts.length?'<small>'+ts.length+' раб.</small>':'')+'</button>'}).join('')+'</div></section><section class="panel"><div class="panel-head"><h2>'+(workDay?'Работы на '+dateStr(workDay):'Журнал за месяц')+'</h2>'+(workDay?button('Весь месяц','clear-day'):'')+'</div>'+taskTable(tasks.filter(t=>!workDay||t.day===workDay))+'</section>';
}
function recommendations(){
  const al=anomalies(month,scope);
  return '<section class="panel" id="recommended"><div class="panel-head"><div><h2>Рекомендации по экономии</h2><p>Сравниваются полные месяцы с показаниями на границах. Порог роста — 20%.</p></div><span class="ico">'+icon('leaf')+'</span></div>'+(!al.length?empty('Сопоставимых превышений за этот месяц нет'):al.map(a=>{const b=branch(a.branch_id),r=cat(a.resource_id);return '<article class="reco"><div><span class="eyebrow">'+esc(b.city)+' · ОПС '+esc(b.code)+'</span><h3>'+esc(advice(a))+'</h3><p>'+esc(r.name)+': '+decimal(a.volume)+' против '+decimal(a.base)+' '+esc(r.unit)+' месяцем ранее (+'+fmt(a.change)+'%).</p><p>Излишек '+decimal(a.excess)+' '+esc(r.unit)+' × '+decimal(a.cost/a.volume)+' ₽ = '+rub(a.effect)+' в месяц при возврате к базе.</p></div>'+(can('task')?button('Назначить','reco-'+a.branch_id+'-'+a.resource_id,'calendar'):'')+'</article>'}).join(''))+'</section>';
}
function analytics(){
  const rows=scopeRows(month,scope),before=scopeRows(period2,scope),cost=sum(rows,'cost'),savings=sum(anomalies(month,scope),'effect'),rid=resource||cats('resource')[0].id;
  const rs=cat(rid),bs=S.branches.filter(b=>!scope||b.id===scope);
  return heading('Аналитика','Сравнение объектов, динамика и оценка перерасхода',periodSelect())+'<div class="filters">'+select('scope',opts([[0,'Вся сеть']],scope)+branchOpts(scope),'Объект аналитики')+'<label class="inline">Сравнить с '+select('compare',opts(S.months.map(m=>[m,monthName(m)]),period2),'Месяц сравнения')+'</label></div><div class="metrics">'+tile('Расходы за период',rub(cost),monthName(month),'wallet')+tile('Расходы за базовый период',rub(sum(before,'cost')),monthName(period2),'calendar','blue')+tile('Потенциал экономии',rub(savings),'Возврат к расходу прошлого месяца','leaf')+'</div><div class="charts">'+chartPanel()+mix()+'</div><section class="panel"><div class="panel-head"><div><h2>Сравнение отделений</h2><p>Расход на м² и на посетителя за выбранный месяц</p></div>'+select('analysis-resource',optsCats('resource',rid),'Ресурс для сравнения')+'</div><div class="table-scroll"><table><thead><tr><th>Отделение</th><th>'+esc(rs.unit)+' / м²</th><th>'+esc(rs.unit)+' / посетителя</th><th>Расход, '+esc(rs.unit)+'</th><th>База, '+esc(rs.unit)+'</th><th>Изменение</th></tr></thead><tbody>'+bs.map(b=>{const r=rows.find(x=>x.branch_id===b.id&&x.resource_id===rid),p=before.find(x=>x.branch_id===b.id&&x.resource_id===rid);return '<tr><td><a href="#branches/'+b.id+'">ОПС '+esc(b.code)+'</a><small>'+esc(b.city)+'</small></td><td>'+(r?decimal(r.volume/b.area):'—')+'</td><td>'+(r&&b.visitors?decimal(r.volume/b.visitors):'—')+'</td><td>'+(r?decimal(r.volume):'—')+'</td><td>'+(p?decimal(p.volume):'—')+'</td><td>'+(r&&p&&p.volume?fmt((r.volume/p.volume-1)*100)+'%':'—')+'</td></tr>'}).join('')+'</tbody></table></div></section>'+recommendations()+'<section class="panel"><div class="panel-head"><div><h2>Сценарий экономии</h2><p>Какую долю выявленного перерасхода удастся устранить?</p></div></div><div class="scenario"><label><output id="fraction">'+scenario+'%</output><input id="scenario" type="range" min="0" max="100" value="'+scenario+'"></label><strong id="estimate">'+rub(savings*scenario/100)+' / мес.</strong></div></section>';
}
const catalogs={type:'Типы объектов',resource:'Ресурсы',work:'Виды работ',equipment:'Оборудование',param:'Параметры'};
const dtypes={text:'Текст',number:'Число',date:'Дата',bool:'Да / нет'};
function catalogPage(){const c=catalogKind;return heading('Справочники','Настройки объектов, ресурсов и эксплуатационных работ',can('catalog')?button('Добавить запись','cat-new','plus','btn primary'):'')+'<div class="tabs">'+Object.entries(catalogs).map(([k,v])=>button(v,'tab-'+k,'','tab '+(k===c?'selected':''))).join('')+'</div><section class="panel"><div class="panel-head"><h2>'+catalogs[c]+'</h2></div><div class="table-scroll"><table><thead><tr><th>Название</th><th>'+(c==='resource'?'Тариф за единицу':c==='param'?'Тип значения':'ID')+'</th><th></th></tr></thead><tbody>'+cats(c).map(v=>'<tr><td>'+esc(v.name)+'</td><td>'+(c==='resource'?decimal(v.rate)+' ₽ / '+esc(v.unit):c==='param'?dtypes[v.dtype]:v.id)+'</td><td class="num">'+(can('catalog')?button('Изменить','cat-'+v.id,'','btn small'):'')+'</td></tr>').join('')+'</tbody></table></div></section>'}
function render(){root.innerHTML=shell(({overview,branches:branchesPage,readings:readingPage,tasks:tasksPage,analytics,catalog:catalogPage})[view]());document.title=nav[view][0]+' · Энергоконтроль'}
const field=(label,html)=>'<label class="field"><span>'+label+'</span>'+html+'</label>';
const input=(name,type='text',v='',attrs='required')=>'<input name="'+name+'" type="'+type+'" value="'+esc(v)+'" '+attrs+'>';
const fieldSelect=(name,options)=>'<select name="'+name+'" required>'+options+'</select>';
function modal(title,body){if(dialog.open)dialog.close();dialog.innerHTML='<div class="modal-head"><h2>'+esc(title)+'</h2><button class="icon-btn" data-act="close" aria-label="Закрыть">'+icon('close')+'</button></div>'+body;dialog.showModal()}
function form(title,fields,submitLabel,send){modal(title,'<form id="form"><div class="form-fields">'+fields+'</div><div class="error" role="alert"></div><div class="form-actions">'+button('Отмена','close')+'<button class="btn primary" type="submit">'+submitLabel+'</button></div></form>');const el=$('#form');el.querySelector('[data-act=close]').type='button';el.onsubmit=async e=>{e.preventDefault();const submit=el.querySelector('[type=submit]');submit.disabled=true;try{const d=Object.fromEntries(new FormData(el));const after=await send(d,el);await load();dialog.close();render();if(typeof after==='function')after();toast('Сохранено')}catch(err){el.querySelector('.error').textContent=err.message}finally{submit.disabled=false}}}
function readingForm(){
  form('Внести показание',field('Отделение',fieldSelect('branch_id',branchOpts(readBranch||S.branches[0]?.id)))+field('Ресурс',fieldSelect('resource_id',optsCats('resource',readResource)))+field('Дата показания',input('day','date',S.today,'required max="'+S.today+'"'))+field('Накопительное показание',input('value','number','','required min="0" step="any"'))+'<p class="hint wide" id="last-reading"></p>','Сохранить показание',async d=>{await api('readings',d);return ()=>{month=d.day.slice(0,7);render()}});
  const last=()=>{const el=$('#form'),r=S.readings.find(x=>x.branch_id===+el.branch_id.value&&x.resource_id===+el.resource_id.value&&x.day<el.day.value);$('#last-reading').textContent=r?'Предыдущее показание '+decimal(r.value)+' '+cat(r.resource_id).unit+' от '+dateStr(r.day)+'.':'Первое показание станет базой для следующего расчёта.'};$('#form').addEventListener('change',last);last();
}
function fileData(file){return new Promise((res,rej)=>{const fr=new FileReader();fr.onload=()=>res(fr.result);fr.onerror=()=>rej(Error('Не удалось прочитать фото'));fr.readAsDataURL(file)})}
function branchForm(b={}){
  const t=(k,l,typ='text',attr='required')=>field(l,input(k,typ,b[k]??'',attr));
  const params=cats('param').map(p=>{const val=b.params?.[p.id]||'',k='p'+p.id;return field(esc(p.name),p.dtype==='bool'?'<select name="'+k+'">'+opts([['','Не задано'],['Да','Да'],['Нет','Нет']],val)+'</select>':input(k,p.dtype==='number'?'number':p.dtype==='date'?'date':'text',val,'step="any"'))}).join('');
  form(b.id?'Редактировать отделение':'Новое отделение',t('code','Почтовый индекс','text','required pattern="[0-9]{6}" maxlength="6"')+t('city','Населённый пункт')+field('Регион',input('region','text',b.region||(S.role==='region'?'Московская область':'')))+t('address','Улица и дом')+field('Тип объекта',fieldSelect('type_id',optsCats('type',b.type_id)))+t('area','Площадь, м²','number','required min=".01" step="any"')+t('floors','Этажей','number','required min="1"')+t('visitors','Посетителей в месяц','number','required min="0"')+t('hours','Режим работы')+t('person','Ответственный')+field('Фото до 1,3 МБ','<input type="file" accept="image/jpeg,image/png,image/webp" name="image">')+field('Оборудование','<div class="checks">'+cats('equipment').map(c=>'<label><input name="equipment" type="checkbox" value="'+c.id+'" '+(b.equipment?.includes(c.id)?'checked':'')+'> '+esc(c.name)+'</label>').join('')+'</div>')+params,'Сохранить',async(d,el)=>{const img=d.image;delete d.image;d.photo=b.photo||'';if(img.size){if(img.size>1300000)throw Error('Выберите файл до 1,3 МБ');d.photo=await fileData(img)}d.equipment=new FormData(el).getAll('equipment');d.params=Object.fromEntries(cats('param').map(c=>[c.id,d['p'+c.id]]));if(b.id)d.id=b.id;await api('branches',d);return ()=>{const saved=S.branches.find(x=>x.code===d.code);go('branches/'+saved.id)}})
}
function taskForm(bid=branchId,note=''){
  form('Назначить работу',field('Отделение',fieldSelect('branch_id',branchOpts(bid)))+field('Вид работ',fieldSelect('work_id',optsCats('work',note?cats('work')[1]?.id:null)))+field('Срок выполнения',input('day','date',workDay||S.today))+field('Исполнитель или подрядчик',input('person'))+field('Комментарий','<textarea name="note" maxlength="1000">'+esc(note)+'</textarea>'),'Назначить',async d=>{await api('tasks',d);return ()=>{workMonth=d.day.slice(0,7);workDay=d.day;go('tasks')}})
}
function catForm(c={}){
  const kind=catalogKind;
  form(c.id?'Изменить запись':'Добавить запись',field('Название',input('name','text',c.name||''))+(kind==='resource'?field('Единица измерения',input('unit','text',c.unit||'',c.id?'readonly':'required'))+field('Тариф за единицу, ₽',input('rate','number',c.rate??'','required min="0" step="any"'))+'<p class="hint wide">Новый тариф применяется к следующим внесённым показаниям. Ранее сохранённые начисления используют прежний тариф.</p>':'')+(kind==='param'?field('Тип значения','<select name="dtype" '+(c.id?'disabled':'')+'>'+opts(Object.entries(dtypes),c.dtype)+'</select>'):''),'Сохранить',async d=>{await api('catalog',{...c,...d,kind})});
}
function importForm(){
  form('Импорт показаний CSV','<p class="hint wide">Файл UTF-8 с заголовком code;resource;day;value. Укажите индекс отделения, название ресурса, дату ГГГГ-ММ-ДД и показание. Все строки сохраняются вместе.</p><button class="text-link" type="button" data-act="template">Скачать пример CSV</button>'+field('Файл показаний','<input required type="file" name="file" accept=".csv,text/csv">'),'Загрузить',async d=>{
    if(d.file.size>2e6)throw Error('Допустимый размер файла — 2 МБ');
    const csv=(await d.file.text()).replace(/^\uFEFF/,'').trim(),lines=csv.split(/\r?\n/),sep=lines[0].includes(';')?';':',';
    const parse=line=>{const values=[];let val='',quoted=false;for(let i=0;i<line.length;i++){const c=line[i];if(c==='"'){if(quoted&&line[i+1]==='"'){val+='"';i++}else quoted=!quoted}else if(c===sep&&!quoted){values.push(val.trim());val=''}else val+=c}if(quoted)throw Error('Незакрытые кавычки в CSV');values.push(val.trim());return values};
    const keys=parse(lines.shift()),ids=keys.includes('branch_id')&&keys.includes('resource_id');
    if(!(ids||['code','resource'].every(k=>keys.includes(k)))||!['day','value'].every(k=>keys.includes(k)))throw Error('Проверьте заголовок CSV');
    const rows=lines.filter(l=>l.trim()).map((l,i)=>{const cells=parse(l),o=Object.fromEntries(keys.map((k,j)=>[k,cells[j]]));const b=ids?branch(o.branch_id):S.branches.find(x=>x.code===o.code),r=ids?cat(o.resource_id):cats('resource').find(x=>x.name===o.resource);if(!b||!r)throw Error('Строка '+(i+2)+'. Не найдено отделение или ресурс');return {branch_id:b.id,resource_id:r.id,day:o.day,value:String(o.value).replace(',','.')}});await api('readings',{rows});return ()=>{month=rows.at(-1).day.slice(0,7);render()}
  })
}
function download(name,content){const url=URL.createObjectURL(new Blob(['\ufeff'+content],{type:'text/csv;charset=utf-8'})),a=document.createElement('a');a.href=url;a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(url),2000)}
function act(k){
  if(k==='menu')return document.body.classList.toggle('nav-open');
  if(k==='close')return dialog.close();
  if(k==='recommend'){scope=0;go('analytics');setTimeout(()=>$('#recommended')?.scrollIntoView({behavior:'smooth'}),100);return}
  if(k==='branch-analysis'){scope=branchId;return go('analytics')}
  if(k==='roles')return modal('Демонстрационная роль','<p class="hint">Выберите участника, чтобы проверить его права и доступные отделения.</p><div class="role-list">'+Object.entries(S.roles).map(([key,r])=>button(r.label+' · '+r.name,'role-'+key,'user','role-btn '+(S.role===key?'selected':''))).join('')+'</div>');
  if(k.startsWith('role-'))return (async()=>{await api('session',{role:k.slice(5)});await load();dialog.close();scope=readBranch=branchId=0;region=query=type='';month=S.months[0]||S.today.slice(0,7);period2=prev(month);go('overview');toast('Роль изменена')})();
  if(k==='alerts')return modal('Напоминания о работах',taskTable(S.tasks.filter(t=>!t.done&&Date.parse(t.day)<=Date.parse(S.today)+7*864e5)));
  if(k==='reading-new')return readingForm();
  if(k==='branch-new'||k==='branch-edit')return branchForm(k==='branch-edit'?branch(branchId):{});
  if(k==='task-new')return taskForm();
  if(k==='cat-new'||k.startsWith('cat-'))return catForm(k==='cat-new'?{}:cat(k.slice(4)));
  if(k.startsWith('tab-')){catalogKind=k.slice(4);return render()}
  if(k.startsWith('reco-')){const [,b,r]=k.split('-');const a=anomalies(month).find(x=>x.branch_id===+b&&x.resource_id===+r);return taskForm(+b,advice(a)+'. '+monthName(month)+', оценка возврата к базе — '+rub(a.effect)+'/мес.')}
  if(k.startsWith('done-'))return (async()=>{await api('complete',{id:+k.slice(5)});await load();if(dialog.open)dialog.close();render();toast('Работа отмечена выполненной')})();
  if(k.startsWith('day-')||k==='clear-day'){workDay=k==='clear-day'?'':k.slice(4);return render()}
  if(k==='import')return importForm();
  if(k==='template'){const r=S.readings[0],c=cat(r.resource_id);return download('example.csv','code;resource;day;value\r\n'+branch(r.branch_id).code+';"'+c.name.replaceAll('"','""')+'";'+S.today+';'+(r.value+1))}
  if(k==='more'){visibleRows+=40;return render()}
  if(k==='export'){const rows=S.readings.filter(r=>r.day.startsWith(month)&&(!readBranch||r.branch_id===readBranch)&&(!readResource||r.resource_id===readResource));return download('readings-'+month+'.csv',['branch_id;resource_id;day;value;usage;rate;cost',...rows.map(r=>[r.branch_id,r.resource_id,r.day,r.value,r.usage,r.rate,r.cost].join(';'))].join('\r\n'))}
}
document.addEventListener('click',async e=>{const el=e.target.closest('[data-act]');if(el){e.preventDefault();try{await act(el.dataset.act)}catch(err){toast(err.message)}}if(e.target.closest('nav a'))document.body.classList.remove('nav-open')});
document.addEventListener('change',e=>{switch(e.target.id){case 'month':month=e.target.value;period2=S.months.includes(prev(month))?prev(month):month;visibleRows=40;break;case 'work-month':if(!e.target.value)return;workMonth=e.target.value;workDay='';break;case 'compare':period2=e.target.value;break;case 'chart-resource':case 'analysis-resource':resource=+e.target.value;break;case 'scope':scope=+e.target.value;break;case 'region':region=e.target.value;break;case 'type':type=e.target.value;break;case 'read-branch':readBranch=+e.target.value;break;case 'read-resource':readResource=+e.target.value;break;default:return}render()});
document.addEventListener('input',e=>{if(e.target.id==='search'){query=e.target.value;const pos=e.target.selectionStart;render();$('#search').focus();$('#search').setSelectionRange(pos,pos)}if(e.target.id==='scenario'){scenario=+e.target.value;$('#fraction').textContent=scenario+'%';$('#estimate').textContent=rub(sum(anomalies(month,scope),'effect')*scenario/100)+' / мес.'}});
dialog.addEventListener('click',e=>{if(e.target===dialog){const r=dialog.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)dialog.close()}});
window.addEventListener('hashchange',route);
(async()=>{try{await load();month=S.months[0]||S.today.slice(0,7);period2=S.months.includes(prev(month))?prev(month):month;workMonth=S.today.slice(0,7);route()}catch(e){root.innerHTML='<p class="empty">Не удалось загрузить сервис. '+esc(e.message)+'</p>'}})();
