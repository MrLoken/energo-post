const T=Object.fromEntries(Object.entries(M.theme).map(([k,id])=>[k,$fig.getVar(id)]));
const fill=c=>[{type:'SOLID',color:T[c]}];
const text=(s,size=14,style='Regular',color='ink',w)=>$fig.text({name:s,characters:s,fontName:{family:'Manrope',style},fontSize:size,lineHeight:{unit:'PERCENT',value:145},fills:fill(color),...(w?{width:w,textAutoResize:'HEIGHT'}:{})});
const V=(name,children=[],o={})=>$fig.autoLayout({name,layoutMode:'VERTICAL',itemSpacing:T.s12,fills:[],...o},children);
const H=(name,children=[],o={})=>$fig.autoLayout({name,layoutMode:'HORIZONTAL',counterAxisAlignItems:'CENTER',itemSpacing:T.s12,fills:[],...o},children);
const grow=()=>V('Гибкий отступ',[],{width:1,height:1,layoutSizingHorizontal:'FILL',layoutSizingVertical:'FILL'});
const icon=(name,size=20)=>$fig.instance(M.icons[name],{width:size,height:size,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED'});
const pill=(label,tone='soft')=>{const n=$fig.instance(M.components.badge,{props:{Label:label},fills:fill(tone)});n.query('TEXT').set({fills:fill(tone==='amberBg'?'amber':'green')});return n};
const button=(label,primary=false)=>{const n=$fig.instance('cc8b558dc7d9684011b6b99ce8e6509399bc836b',{name:'Кнопка / '+label,props:{Variant:primary?'Primary':'Neutral',State:'Default',Size:'Medium','Label#2:0':label,'Has Icon Start#4:128':false,'Has Icon End#4:64':false},height:44,layoutSizingVertical:'FIXED',cornerRadius:T.r8,fills:fill(primary?'green':'white'),strokes:primary?[]:fill('line'),strokeWeight:1});n.query('TEXT').set({fontName:{family:'Manrope',style:'SemiBold'},fontSize:13,fills:fill(primary?'white':'ink')});return n};
const field=(label,value,w=480)=>{const n=$fig.instance('c28150b04d333d34ed9d2b77abd9f2f54e1a878a',{name:'Поле / '+label,props:{State:'Default','Value Type':'Default','Label#280:41':label,'Value#630:14':value,'Has Description#611:20':false,'Has Error#72:6':false},width:w,layoutSizingHorizontal:'FIXED'});n.query('TEXT').set({fontName:{family:'Manrope',style:'Regular'},fontSize:14,fills:fill('ink')});return n};
const card=(name,children,o={})=>V(name,children,{paddingTop:T.s24,paddingBottom:T.s24,paddingLeft:T.s24,paddingRight:T.s24,cornerRadius:T.r16,fills:fill('white'),strokes:fill('line'),strokeWeight:1,itemSpacing:T.s20,...o});
const metric=(label,value,caption)=>$fig.instance(M.components.kpi,{props:{Label:label,Value:value,Caption:caption},layoutSizingHorizontal:'FILL'});
const sectionhead=(title,right,caption)=>H('Заголовок раздела',[V('Название',[text(title,18,'Bold'),...(caption?[text(caption,12,'Regular','muted')]:[])],{itemSpacing:T.s4}),...(right?[grow(),right]:[])],{layoutSizingHorizontal:'FILL'});
const navs=[['Обзор сети','grid'],['Отделения','building'],['Показания','meter'],['Работы','calendar'],['Аналитика','chart'],['Справочники','book']];
const sidebar=(active)=>V('Навигация',[
 H('Логотип',[V('Знак',[icon('leaf',26)],{paddingTop:T.s8,paddingBottom:T.s8,paddingLeft:T.s8,paddingRight:T.s8,fills:fill('lime'),cornerRadius:T.r12}),V('Бренд',[text('Энергоконтроль',16,'Bold','white'),text('ПОЧТОВАЯ СЕТЬ',9,'Medium','lime')],{itemSpacing:0})],{itemSpacing:T.s8}),
 V('Меню',[text('РАБОЧЕЕ ПРОСТРАНСТВО',9,'SemiBold','lime'),...navs.map(([label,k])=>$fig.instance(M.components.nav,{name:'Меню / '+label,props:{Label:label,Icon:M.icons[k]},fills:label===active?fill('green'):[]}))],{itemSpacing:T.s8,paddingTop:T.s32}),
 grow(),card('Контекст сети',[text('12 отделений',16,'SemiBold','white'),text('5 регионов · Россия',12,'Regular','lime')],{width:208,layoutSizingHorizontal:'FIXED',paddingTop:T.s16,paddingBottom:T.s16,paddingLeft:T.s16,paddingRight:T.s16,strokes:[],fills:fill('green'),itemSpacing:T.s4}),
 H('Профиль',[V('Аватар',[text('АМ',12,'Bold','forest')],{paddingTop:T.s8,paddingBottom:T.s8,paddingLeft:T.s8,paddingRight:T.s8,fills:fill('lime'),cornerRadius:T.r20}),V('Пользователь',[text('Анна Миронова',12,'SemiBold','white'),text('Администратор',11,'Regular','lime')],{itemSpacing:0})])
],{width:240,height:1280,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',paddingTop:T.s24,paddingBottom:T.s24,paddingLeft:T.s16,paddingRight:T.s16,itemSpacing:T.s24,fills:fill('forest')});
const screen=(name,active,title,subtitle,content,actions=[],x=0,y=0)=>$fig.autoLayout({name,x,y,layoutMode:'HORIZONTAL',width:1440,height:1280,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',itemSpacing:0,fills:fill('bg'),clipsContent:true},[
 sidebar(active),V('Рабочая область',[
 H('Верхняя панель',[text('Рабочее пространство',12,'Regular','muted'),icon('right',14),text(active,12,'SemiBold'),grow(),pill('Демонстрационные данные'),icon('bell')],{width:1200,height:72,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',paddingLeft:T.s32,paddingRight:T.s32,fills:fill('white'),strokes:fill('line'),strokeBottomWeight:1,strokeTopWeight:0,strokeRightWeight:0,strokeLeftWeight:0}),
 V('Содержимое',[
 H('Заголовок страницы',[V('Название страницы',[text(title,32,'Bold'),text(subtitle,13,'Regular','muted')],{itemSpacing:T.s8}),grow(),...actions],{layoutSizingHorizontal:'FILL'}),...content
 ],{width:1200,layoutSizingHorizontal:'FIXED',paddingTop:T.s32,paddingBottom:T.s32,paddingLeft:T.s32,paddingRight:T.s32,itemSpacing:T.s24})
 ],{itemSpacing:0,width:1200,layoutSizingHorizontal:'FIXED'})]);
const chart=(width=632,height=186)=>{
 const p=$fig.frame({name:'График / Расходы',width,height,fills:[]});
 for(let i=0;i<4;i++){p.append($fig.rectangle({name:'Линия сетки',x:44,y:12+i*43,width:width-56,height:1,fills:fill('line')}));p.append(text(String(600-i*150),10,'Regular','muted').set({x:0,y:4+i*43}));}
 const vals=[47.4,40.2,50.3,54.5,46.1,33.8],step=(width-74)/5;
 let d='M 50 '+vals[0];for(let i=1;i<6;i++)d+=' C '+(50+(i-1)*step+step*.5)+' '+vals[i-1]+' '+(50+i*step-step*.5)+' '+vals[i]+' '+(50+i*step)+' '+vals[i];
 p.append($fig.svg('<svg xmlns="http://www.w3.org/2000/svg" width="'+width+'" height="'+height+'" viewBox="0 0 '+width+' '+height+'"><path d="'+d+' L '+(width-24)+' 145 L 50 145 Z" fill="#EBF2E9"/><path d="'+d+'" stroke="#21795C" stroke-width="3" fill="none"/></svg>',{name:'Кривая расходов',x:0,y:0}));
 ['Май','Июн','Июл','Авг','Сен','Окт'].forEach((m,i)=>p.append(text(m,11,'Regular','muted').set({x:38+i*step,y:163})));
 return p;
};
const tablehead=(labels,widths)=>H('Заголовки таблицы',labels.map((s,i)=>V(s,[text(s,11,'Medium','muted')],{width:widths[i],layoutSizingHorizontal:'FIXED'})),{layoutSizingHorizontal:'FILL',height:42,layoutSizingVertical:'FIXED',paddingLeft:T.s16,paddingRight:T.s16,itemSpacing:T.s16,fills:fill('bg'),cornerRadius:T.r8});
const branchRows=()=>[
 ['ОПС 141400 · Химки','Московская область','368 м²','61 804 ₽'],['ОПС 101000 · Москва','Москва','180 м²','30 154 ₽'],['ОПС 190000 · Санкт-Петербург','Санкт-Петербург','227 м²','30 486 ₽'],['ОПС 420111 · Казань','Татарстан','274 м²','37 796 ₽'],['ОПС 119019 · Москва','Москва','321 м²','42 666 ₽']
].map((r,i)=>{const n=$fig.instance(M.components.branchrow,{name:'Отделение / '+r[0],props:{Branch:r[0],Region:r[1],Area:r[2],Cost:r[3]},layoutSizingHorizontal:'FILL'});n.query('INSTANCE[name="Status / Badge"]').set({props:{Label:i===2||i===4?'В норме':'Перерасход'},fills:fill(i===2||i===4?'soft':'amberBg')});return n});
