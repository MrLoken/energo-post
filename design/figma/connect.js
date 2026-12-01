// Semantic corrections and a linked prototype.
$fig.get('0:1').set({name:'Энергоконтроль · Макеты и компоненты'});
const overview=await figma.getNodeByIdAsync(S.overview.id);
const plot=overview.query('FRAME[name="График / Расходы"]').first();
if(plot)$fig.get(plot.id).replace(chart(616,186));
// Make calendar completion visible, then provide the corresponding result state.
const calendar=await figma.getNodeByIdAsync(S.calendar.id);
const journal=calendar.query('FRAME[name="Журнал работ"]').first();
if(journal)$fig.get(journal.id).append(H('Выполнение задачи',[text('После проверки приложите результат и подтвердите выполнение.',12,'Regular','muted'),grow(),button('Отметить выполнение',true)],{layoutSizingHorizontal:'FILL'}));
const done=$fig.get(S.calendar.id).clone({name:'16 · Работа выполнена',x:1650,y:4440});
const cover=V('Начните здесь / О проекте',[
 text('Энергоконтроль',54,'Bold','white'),text('Единое пространство эксплуатации почтовой сети',22,'Medium','lime'),
 H('Что внутри',[text('12 desktop-экранов',14,'SemiBold','white'),text('3 мобильных экрана',14,'SemiBold','white'),text('Компоненты + переменные + переходы',14,'SemiBold','white')],{itemSpacing:T.s40}),
 text('Начните с «01 · Обзор сети» и нажмите Present. Макеты редактируются: тексты, карточки, таблицы, формы и графики.',14,'Regular','lime'),
 text('Три сценария: перерасход → проверка → выполнение; показание → расчёт → сохранение; новый параметр → карточка объекта.',13,'Regular','lime')
],{x:0,y:-500,width:6240,height:340,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',paddingTop:T.s40,paddingBottom:T.s40,paddingLeft:T.s40,paddingRight:T.s40,itemSpacing:T.s16,cornerRadius:T.r20,fills:fill('forest')});
await $fig.done();
S.completed={id:done.node.id,name:done.node.name,width:1440,height:1280};
$fig.get(done.node.id).query('TEXT[name="Работы и обслуживание"]').set({characters:'Работа выполнена'});
const completedRows=done.node.query('INSTANCE[name="Work / Row"]');
const firstRow=completedRows.first();if(firstRow){$fig.get(firstRow.id).set({props:{Date:'28 ноября'}});const status=firstRow.query('INSTANCE[name="Status / Badge"]').first();if(status)$fig.get(status.id).set({props:{Label:'Выполнено'},fills:fill('soft')});}
const navTargets={'Обзор сети':'overview','Отделения':'registry','Показания':'readings','Работы':'calendar','Аналитика':'analytics','Справочники':'settings'};
const buttonTargets={'Разобрать рекомендации':'recommendation','Все отделения':'registry','Добавить отделение':'newbranch','Создать отделение':'registry','Внести показания':'entry','Импорт CSV':'csv','Проверить и сохранить':'readings','Посмотреть расчёт':'recommendation','Разобрать причину':'recommendation','Все рекомендации':'analytics','Назначить проверку':'calendar','Назначить работу':'recommendation','Отметить выполнение':'completed','Добавить параметр':'parameter','Создать параметр':'settings','К журналу показаний':'readings','Проверить заново':'entry','Настроить интеграции':'settings'};
const edges=[];
const link=async(node,destination)=>{if(!node||!destination)return;let top=node;while(top.parent&&top.parent.type!=='PAGE')top=top.parent;if(top.id===destination)return;await node.setReactionsAsync([{trigger:{type:'ON_CLICK'},actions:[{type:'NODE',destinationId:destination,navigation:'NAVIGATE',transition:{type:'DISSOLVE',duration:.18,easing:{type:'EASE_OUT'}},resetScrollPosition:true}]}]);edges.push({from:node.id,to:destination});};
await $fig.done();
for(const [key,record]of Object.entries(S)){
 const root=await figma.getNodeByIdAsync(record.id);
 for(const node of root.query('INSTANCE')){
  if(node.name.startsWith('Меню / '))await link(node,S[navTargets[node.name.slice(7)]]?.id);
  if(node.name.startsWith('Кнопка / ')){
   const label=node.name.slice(9);
   let target=buttonTargets[label];
   if(key==='mobilehome'&&label==='Внести показания')target='mobileentry';
   if(key==='mobileentry'&&label==='Сохранить показание')target='success';
   if(key==='success'&&label==='Вернуться к отделению')target='mobilehome';
   if(label==='Отмена')target=['newbranch'].includes(key)?'registry':['parameter'].includes(key)?'settings':'readings';
   if(label==='Ресурсы')target='readings';
   if(label==='Работы')target='calendar';
   await link(node,S[target]?.id);
  }
  if(node.name.startsWith('Отделение / ')||node.name==='Table / Branch row')await link(node,S.detail.id);
 }
 for(const n of root.query('INSTANCE[name^="Меню / "] VECTOR'))$fig.get(n.id).set({strokes:fill('lime')});
 if(key.startsWith('mobile')||key==='success'){
  const menu=root.query('FRAME[name="Мобильное меню"]').first();
  if(menu)for(const node of menu.children)await link(node,node.name==='Показания'?S.mobileentry.id:S.mobilehome.id);
 }
}
figma.currentPage.flowStartingPoints=[{nodeId:S.overview.id,name:'Обзор сети → перерасход → работа'},{nodeId:S.mobilehome.id,name:'Сотрудник → ввод показания'}];
await $fig.done();
return {screens:S,cover:cover.node.id,links:edges.length};
