// Локальная воспроизводимая запись демо; секреты читаются только из игнорируемого preview.env.
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';
const root=fileURLToPath(new URL('../',import.meta.url));
const {chromium}=await import(process.env.PLAYWRIGHT_MODULE||'playwright');
const env=Object.fromEntries((await fs.readFile(path.join(root,'.preview/preview.env'),'utf8')).split('\n').filter(l=>l.includes('=')).map(l=>{const i=l.indexOf('=');return[l.slice(0,i),l.slice(i+1)];}));
const output=path.join(root,'submission');const raw=path.join(root,'.preview/recording');await fs.mkdir(raw,{recursive:true});await fs.mkdir(path.join(output,'screenshots'),{recursive:true});await fs.mkdir(path.join(output,'examples'),{recursive:true});
const browser=await chromium.launch({headless:true,slowMo:180,executablePath:process.env.CHROMIUM_EXECUTABLE});let context,page;
const timeline=[];let beginning;
try{
 const loginContext=await browser.newContext({locale:'ru-RU',timezoneId:'Europe/Moscow',viewport:{width:1600,height:900}});const login=await loginContext.newPage();
 await login.goto('http://localhost:8081/');await login.getByRole('textbox',{name:'Рабочая почта',exact:true}).fill(env.BOOTSTRAP_ADMIN_EMAIL);await login.getByLabel('Пароль',{exact:true}).fill(env.BOOTSTRAP_ADMIN_PASSWORD);
 const response=login.waitForResponse(r=>r.url().endsWith('/api/v1/auth/login')&&r.request().method()==='POST');await login.getByRole('button',{name:'Войти',exact:true}).click();const session=await(await response).json();assert.ok(session.csrfToken);
 await login.getByRole('heading',{name:'Мониторинг сети',exact:true}).waitFor();
 const initialReadings=[];let cursor=null;
 do{const query=new URLSearchParams({limit:'200'});if(cursor)query.set('cursor',cursor);const response=await loginContext.request.get('http://localhost:8081/api/v1/readings?'+query,{headers:{Authorization:'Bearer '+session.accessToken}});assert.ok(response.ok());const body=await response.json();initialReadings.push(...body.items);cursor=body.nextCursor;}while(cursor);
 const storage=await loginContext.storageState();await loginContext.close();
 context=await browser.newContext({storageState:storage,locale:'ru-RU',timezoneId:'Europe/Moscow',viewport:{width:1600,height:900},recordVideo:{dir:raw,size:{width:1600,height:900}}});
 await context.addInitScript(token=>{if(location.origin==='http://localhost:8081'&&!sessionStorage.getItem('energo-csrf'))sessionStorage.setItem('energo-csrf',token);},session.csrfToken);
 page=await context.newPage();beginning=Date.now();await page.goto('http://localhost:8081/#overview');await page.getByRole('heading',{name:'Мониторинг сети',exact:true}).waitFor();
 const narration=JSON.parse(await fs.readFile(path.join(root,'submission/narration.json'),'utf8'));
 const snapshot=JSON.parse(await fs.readFile(path.join(root,'web/public/demo-state.json'),'utf8'));

 let parameter='Контроль энергосбережения';let work;
 async function pointAt(loc){await loc.scrollIntoViewIfNeeded();const box=await loc.boundingBox();if(box)await page.mouse.move(box.x+box.width/2,box.y+box.height/2,{steps:18});await page.waitForTimeout(300);}
 async function click(loc){await pointAt(loc);await loc.click();}
 async function select(loc,value){await pointAt(loc);await loc.selectOption(value);}
 async function route(name){await click(page.getByRole('link',{name,exact:true}));}
 async function period(){await select(page.getByRole('combobox',{name:'Отчётный месяц',exact:true}),'2026-10');}
 async function closed(){await page.locator('dialog[open]').waitFor({state:'hidden'});}
 async function step(key,action){const n=narration.find(s=>s.key===key);assert.ok(n&&n.audioSeconds>0,'Missing narration '+key);const start=(Date.now()-beginning)/1000;console.log('STEP '+key);await action();const hold=process.env.RECORD_FAST?1:n.audioSeconds+3;await page.waitForTimeout(Math.max(1000,hold*1000-(Date.now()-beginning-start*1000)));timeline.push({...n,start,end:(Date.now()-beginning)/1000});await page.screenshot({path:path.join(output,'screenshots',key+'.png')});}
 await page.evaluate(()=>{let e=document.createElement('div');e.style.cssText='position:fixed;left:0;top:0;width:30px;height:30px;border:3px solid #f59e0b;border-radius:50%;background:#fbbf2433;z-index:2147483647;pointer-events:none;transform:translate(-50%,-50%);display:none';document.body.append(e);document.addEventListener('mousemove',ev=>{e.style.display='block';e.style.left=ev.clientX+'px';e.style.top=ev.clientY+'px';});});
 await step('intro',async()=>{await period();await page.getByText('523 925 ₽',{exact:true}).waitFor();});
 await step('period',async()=>{await pointAt(page.getByRole('combobox',{name:'Отчётный месяц',exact:true}));});
 await step('anomaly',async()=>{await pointAt(page.getByRole('button',{name:'Открыть рекомендацию 141400',exact:true}));});
 await step('recommendation',async()=>{await click(page.getByRole('button',{name:'Открыть рекомендацию 141400',exact:true}));});
 await step('scenario',async()=>{const l=page.getByRole('slider',{name:'Сокращение излишка',exact:true});await pointAt(l);await l.fill('50');});
 await step('settings',async()=>{await route('Справочники и доступ');await click(page.getByRole('button',{name:'Параметры',exact:true}));let i=1;while(await page.getByRole('cell',{name:parameter,exact:true}).count())parameter='Контроль энергосбережения '+(++i);});
 await step('parameter-form',async()=>{await click(page.getByRole('button',{name:'Добавить запись',exact:true}));await page.getByRole('textbox',{name:'Название параметра',exact:true}).pressSequentially(parameter,{delay:75});await select(page.getByRole('combobox',{name:'Тип значения',exact:true}),'boolean');});
 await step('parameter-saved',async()=>{await click(page.getByRole('button',{name:'Подтвердить',exact:true}));await closed();await page.getByRole('cell',{name:parameter,exact:true}).waitFor();});
 await step('registry',async()=>{await route('Отделения');await select(page.getByRole('combobox',{name:'Регион',exact:true}),{label:'Московская область'});await select(page.getByRole('combobox',{name:'Тип отделения',exact:true}),{label:'Городское'});});
 await step('branch-card',async()=>{await select(page.getByRole('combobox',{name:'Регион',exact:true}),'');await select(page.getByRole('combobox',{name:'Тип отделения',exact:true}),'');await click(page.getByRole('link',{name:'Открыть отделение 101000',exact:true}));});
 await step('branch-edit',async()=>{await click(page.getByRole('button',{name:'Редактировать',exact:true}));await select(page.getByRole('combobox',{name:parameter,exact:true}),'true');});
 await step('branch-saved',async()=>{await click(page.getByRole('button',{name:'Подтвердить',exact:true}));await closed();await page.reload();await page.locator('dl div').filter({has:page.getByText(parameter,{exact:true})}).getByText('Да',{exact:true}).waitFor();await pointAt(page.getByText(parameter,{exact:true}));});
 await step('readings',async()=>{await route('Ресурсы и показания');await click(page.getByRole('button',{name:'Импорт CSV',exact:true}));});
 await step('import-preview',async()=>{
  const resource=snapshot.catalog.find(c=>c.kind==='resource'&&c.name==='Электроэнергия');const branch=snapshot.branches.find(b=>b.code==='101000');const baseline=Number(snapshot.readings.find(r=>r.branch_id===branch.id&&r.resource_id===resource.id&&r.day==='2026-11-01').value);
  const register=snapshot.registers.find(r=>r.branchId===branch.id&&r.resourceId===resource.id);const occupied=new Set(initialReadings.filter(r=>r.registerId===register.id).map(r=>new Date(r.measuredAt).toLocaleDateString('sv-SE',{timeZone:'Europe/Moscow'})));let day=2;while(day<29&&occupied.has('2026-11-'+String(day).padStart(2,'0')))day++;assert.ok(day<29);
  const csv='\uFEFFbranch_code;resource;day;value\n101000;Электроэнергия;2026-11-'+String(day).padStart(2,'0')+';'+(baseline+(day-1)/3).toFixed(3)+'\n101000;Электроэнергия;2026-12-11;'+(baseline+10).toFixed(3)+'\n';
  const file=path.join(output,'examples','readings-partial.csv');await fs.writeFile(file,csv);await page.locator('input[type=file]').setInputFiles(file);
 });
 await step('import-result',async()=>{await click(page.getByRole('button',{name:'Загрузить показания',exact:true}));await page.getByText('Сохранено или подтверждено повторно: 1. Ошибок: 1.',{exact:true}).waitFor({timeout:30000});});
 await step('calendar',async()=>{await click(page.getByRole('button',{name:'Закрыть',exact:true}));await route('Работы и заявки');});
 await step('work-form',async()=>{await click(page.getByRole('button',{name:'Назначить работу',exact:true}));work=snapshot.catalog.find(c=>c.kind==='work'&&/обслуж/i.test(c.name))||snapshot.catalog.find(c=>c.kind==='work');await select(page.getByRole('combobox',{name:'Вид работы',exact:true}),work.id);await page.getByRole('textbox',{name:'Основание и комментарий',exact:true}).pressSequentially('Проверка энергооборудования по результатам анализа',{delay:60});});
 const row=()=>page.getByRole('row').filter({hasText:work.name}).filter({hasText:new Date(snapshot.today+'T12:00:00Z').toLocaleDateString('ru-RU')}).last();
 await step('work-start',async()=>{await click(page.getByRole('button',{name:'Подтвердить',exact:true}));await closed();await click(row().getByRole('button',{name:'Начать',exact:true}));await page.getByRole('textbox',{name:'Комментарий',exact:true}).pressSequentially('Выполнение начато',{delay:65});await click(page.getByRole('button',{name:'Подтвердить',exact:true}));await closed();await row().scrollIntoViewIfNeeded();});
 await step('work-submit',async()=>{await click(row().getByRole('button',{name:'Сдать работу',exact:true}));await page.getByRole('textbox',{name:'Комментарий',exact:true}).pressSequentially('Проверка завершена, требуется независимая приёмка',{delay:55});await click(page.getByRole('button',{name:'Подтвердить',exact:true}));await closed();await row().getByText('На приёмке',{exact:true}).waitFor();await row().scrollIntoViewIfNeeded();});
 await step('analytics',async()=>{await route('Аналитика');await period();});
 await step('comparison',async()=>{await page.getByRole('heading',{name:'Сравнение отделений и периодов',exact:true}).scrollIntoViewIfNeeded();await select(page.getByRole('combobox',{name:'Ресурс сравнения',exact:true}),snapshot.catalog.find(c=>c.kind==='resource'&&c.name==='Вода').id);await select(page.getByRole('combobox',{name:'Базовый период',exact:true}),'2026-09');await page.mouse.wheel(0,320);});
 await step('export',async()=>{const d=page.waitForEvent('download');await click(page.getByRole('button',{name:'Скачать аналитический отчёт',exact:true}));await(await d).saveAs(path.join(output,'examples','comparison.csv'));});
 await step('roles',async()=>{await route('Справочники и доступ');await page.getByRole('heading',{name:'Пользователи и роли',exact:true}).scrollIntoViewIfNeeded();});
 await step('scope',async()=>{await select(page.getByRole('combobox',{name:'Область',exact:true}),'region');});
 await step('delivery',async()=>{await route('Мониторинг сети');await period();await page.getByRole('heading',{name:'Мониторинг сети',exact:true}).scrollIntoViewIfNeeded();});
 const video=page.video();await context.close();context=null;await video.saveAs(path.join(output,'energo-post-screencast.webm'));await fs.writeFile(path.join(output,'screencast-timeline.json'),JSON.stringify(timeline,null,2));console.log('VIDEO_READY '+timeline.at(-1).end.toFixed(1)+' seconds');
}catch(error){if(page)await page.screenshot({path:path.join(raw,'failure.png')}).catch(()=>{});throw error;}
finally{await context?.close();await browser.close();}
