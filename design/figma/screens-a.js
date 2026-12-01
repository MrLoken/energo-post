const flow={};
// 01. Network overview.
const hero=H('Потенциал экономии',[
 V('Денежный эффект',[text('ВОЗМОЖНОСТЬ ДЛЯ ВАШЕЙ СЕТИ',10,'Bold','lime'),H('Сумма',[text('30 459 ₽',44,'SemiBold','white'),text('/ месяц',15,'Regular','lime')],{counterAxisAlignItems:'BASELINE'}),text('Оценка при возврате потребления к уровню сентября',12,'Regular','lime')],{itemSpacing:T.s4}),
 grow(),V('Переход к действиям',[pill('4 точки роста'),button('Разобрать рекомендации',true)],{itemSpacing:T.s16})
],{layoutSizingHorizontal:'FILL',paddingLeft:T.s32,paddingRight:T.s32,paddingTop:T.s24,paddingBottom:T.s24,cornerRadius:T.r20,fills:fill('forest')});
const donut=$fig.frame({name:'Диаграмма / Доли ресурсов',width:152,height:152,fills:[]});
let a=-Math.PI/2;for(const [v,c]of [[.435,'green'],[.466,'lime'],[.047,'blue'],[.052,'amber']]){donut.append($fig.ellipse({name:'Доля / '+c,x:0,y:0,width:152,height:152,arcData:{startingAngle:a,endingAngle:a+v*2*Math.PI-.025,innerRadius:.76},fills:fill(c)}));a+=v*2*Math.PI;}
donut.append(text('4',32,'SemiBold').set({x:65,y:42}),text('ресурса',11,'Regular','muted').set({x:52,y:85}));
const mix=card('Структура расходов',[sectionhead('По ресурсам',null,'Октябрь 2026 · доля в рублях'),H('Состав',[donut,V('Легенда',[['Электроэнергия','43,5%','green'],['Тепло','46,6%','lime'],['Газ','4,7%','blue'],['Вода','5,2%','amber']].map(([n,v,c])=>H(n,[$fig.ellipse({name:n,width:7,height:7,fills:fill(c)}),text(n,11),grow(),text(v,11,'Bold')],{width:210,layoutSizingHorizontal:'FIXED'})),{itemSpacing:T.s16})],{itemSpacing:T.s20})],{width:448,layoutSizingHorizontal:'FIXED'});
const overview=screen('01 · Обзор сети','Обзор сети','Обзор сети','Единая картина потребления и эксплуатации',[
 hero,H('Ключевые показатели',[metric('Расходы за октябрь','523 925 ₽','+8,9% к сентябрю · все ресурсы'),metric('Стоимость на м²','141,14 ₽','Суммарная площадь сети · 3 712 м²'),metric('Отделения с перерасходом','4 из 12','Рост расхода ресурса более чем на 20%')],{layoutSizingHorizontal:'FILL',itemSpacing:T.s20}),
 H('Аналитические панели',[card('Динамика расходов',[sectionhead('Динамика расходов',pill('Все ресурсы'),'Май - октябрь · тыс. ₽'),chart(616,186)],{width:664,layoutSizingHorizontal:'FIXED'}),mix],{itemSpacing:T.s24,counterAxisAlignItems:'MIN'}),
 card('Приоритетные отделения',[sectionhead('Требуют внимания',button('Все отделения')),tablehead(['Отделение','Регион','Площадь','Расходы','Статус'],[260,190,100,130,150]),...branchRows().slice(0,2)],{layoutSizingHorizontal:'FILL',itemSpacing:T.s8}),
 text('Обновлено 28 ноября 2026 · Все данные синтетические',11,'Regular','muted')
],[button('Октябрь 2026')],0,0);flow.overview=overview;
// 02. Branch registry.
const registry=screen('02 · Реестр отделений','Отделения','Отделения','12 объектов · 5 регионов · 3 712 м² общей площади',[
 H('Фильтры',[button('Поиск по индексу или адресу'),button('Все регионы'),button('Все типы'),button('Статус потребления'),grow(),pill('Таблица')],{layoutSizingHorizontal:'FILL'}),
 card('Реестр',[tablehead(['Отделение','Регион','Площадь','Расходы','Статус'],[260,190,100,130,150]),...branchRows(),...[
 ['ОПС 188300 · Гатчина','Ленинградская область','415 м²','55 738 ₽'],['ОПС 140000 · Люберцы','Московская область','462 м²','62 992 ₽']
 ].map(r=>$fig.instance(M.components.branchrow,{props:{Branch:r[0],Region:r[1],Area:r[2],Cost:r[3]},layoutSizingHorizontal:'FILL'})),H('Пагинация',[text('Показано 7 из 12 отделений',12,'Regular','muted'),grow(),button('1'),button('2')],{layoutSizingHorizontal:'FILL',paddingTop:T.s12})],{layoutSizingHorizontal:'FILL',itemSpacing:T.s4}),
 card('Пояснение',[H('Область доступа',[icon('building'),text('Ваша сеть, ваши правила',16,'Bold')]),text('Фильтруйте отделения по региону, типу и параметрам. Набор полей настраивается в справочниках.',13,'Regular','muted')],{layoutSizingHorizontal:'FILL',fills:fill('soft'),strokes:[]})
],[button('Экспорт CSV'),button('Добавить отделение',true)],1600,0);flow.registry=registry;
// 03. Branch detail, with an editable floor plan.
const floor=$fig.frame({name:'План / помещения',width:390,height:198,fills:fill('bg'),cornerRadius:T.r12});
floor.append($fig.rectangle({name:'Контур отделения',x:22,y:20,width:345,height:157,strokes:fill('green'),strokeWeight:2,fills:fill('white')}));
floor.append($fig.rectangle({name:'Зал обслуживания',x:24,y:22,width:210,height:153,fills:fill('soft')}));
floor.append($fig.rectangle({name:'Перегородка',x:235,y:22,width:2,height:153,fills:fill('green')}));
floor.append($fig.rectangle({name:'Перегородка склада',x:237,y:95,width:128,height:2,fills:fill('green')}));
floor.append(text('Зал обслуживания',12,'SemiBold','green').set({x:58,y:80}),text('Склад',12,'SemiBold').set({x:277,y:51}),text('Тех. узел',12,'SemiBold').set({x:272,y:129}));
const detail=screen('03 · Карточка отделения','Отделения','ОПС 141400 · Химки','Московская область, ул. Московская, 14',[
 H('Вкладки',[pill('Об объекте'),button('Ресурсы'),button('Работы'),button('Документы'),grow(),pill('Перерасход тепла','amberBg')],{layoutSizingHorizontal:'FILL'}),
 H('Паспорт и план',[card('Паспорт отделения',[sectionhead('Паспорт объекта',button('Редактировать')),H('Ряд фактов',[V('Площадь',[text('Площадь',12,'Regular','muted'),text('368 м²',24,'SemiBold')],{width:170}),V('Этажность',[text('Этажность',12,'Regular','muted'),text('1 этаж',24,'SemiBold')],{width:170}),V('Посещаемость',[text('Посетителей / мес.',12,'Regular','muted'),text('4 048',24,'SemiBold')])]),H('Режим и тип',[V('Режим',[text('Режим работы',12,'Regular','muted'),text('Пн-сб, 09:00-20:00',13,'SemiBold')],{width:250}),V('Тип',[text('Тип отделения',12,'Regular','muted'),text('Городское',13,'SemiBold')])]),H('Ответственный',[V('Аватар',[text('МО',12,'Bold','green')],{paddingTop:T.s12,paddingLeft:T.s12,paddingRight:T.s12,paddingBottom:T.s12,fills:fill('soft'),cornerRadius:T.r12}),V('Сотрудник',[text('Мария Орлова',14,'SemiBold'),text('Ответственный за объект',12,'Regular','muted')],{itemSpacing:T.s4})])],{width:664,layoutSizingHorizontal:'FIXED'}),card('План отделения',[sectionhead('План отделения',pill('Схема')),floor,text('Синтетический план · 3 зоны',11,'Regular','muted')],{width:448,layoutSizingHorizontal:'FIXED'})],{itemSpacing:T.s24,counterAxisAlignItems:'MIN'}),
 H('Удельные показатели',[metric('Тепло / м²','0,041 Гкал','15,132 Гкал ÷ 368 м²'),metric('Тепло / посетителя','0,0037 Гкал','15,132 Гкал ÷ 4 048 посетителей'),metric('Расходы объекта','61 804 ₽','Октябрь 2026 · 4 ресурса')],{layoutSizingHorizontal:'FILL',itemSpacing:T.s20}),
 card('Отклонение',[sectionhead('Расход тепла выше обычного',pill('+63,5%','amberBg')),text('15,132 Гкал в октябре против 9,252 Гкал в сентябре. Проверьте настройки теплового узла и режим отопления.',14,'Regular','ink',1040),H('Эффект и действие',[V('Потенциал',[text('13 994 ₽ / мес.',28,'SemiBold','green'),text('Оценка при возврате к базе',12,'Regular','muted')],{itemSpacing:T.s4}),grow(),button('Посмотреть расчёт',true)],{layoutSizingHorizontal:'FILL'})],{layoutSizingHorizontal:'FILL',fills:fill('soft'),strokes:[]})
],[button('Внести показания',true)],3200,0);flow.detail=detail;
// 04. Readings.
const readings=screen('04 · Показания','Показания','Показания ресурсов','От накопительных показаний - к понятной стоимости',[
 H('Сводка учёта',[metric('Период','Октябрь 2026','Показания на границах месяца'),metric('Полнота данных','12 из 12','Все отделения передали показания'),metric('Ресурсы','4','Электроэнергия · тепло · вода · газ')],{layoutSizingHorizontal:'FILL',itemSpacing:T.s20}),
 H('Фильтры',[button('Все отделения'),button('Все ресурсы'),button('Октябрь 2026'),grow(),button('Скачать CSV')],{layoutSizingHorizontal:'FILL'}),
 card('Журнал показаний',[sectionhead('Журнал показаний',pill('48 записей')),tablehead(['Дата','Отделение','Ресурс','Показание','Расход','Стоимость'],[115,145,205,130,115,160]),...[
 ['31.10.2026','ОПС 101000','Электроэнергия','23 841,951','2 247,8 кВт·ч','16 296,55 ₽'],['31.10.2026','ОПС 141400','Тепло','10 213,164','15,132 Гкал','36 014,16 ₽'],['31.10.2026','ОПС 420111','Вода','10 642,890','60,225 м³','3 131,70 ₽'],['31.10.2026','ОПС 190000','Электроэнергия','25 971,810','1 861,4 кВт·ч','13 495,15 ₽'],['31.10.2026','ОПС 119019','Газ','12 430,560','260,01 м³','2 184,08 ₽']
 ].map(r=>$fig.instance(M.components.readingrow,{props:{Day:r[0],Branch:r[1],Resource:r[2],Value:r[3],Usage:r[4],Cost:r[5]},layoutSizingHorizontal:'FILL'}))],{layoutSizingHorizontal:'FILL',itemSpacing:T.s8}),
 card('Формула расчёта',[H('Иконка и текст',[icon('meter'),text('Расход = текущее показание − предыдущее',16,'Bold')]),text('Стоимость = расход × сохранённый тариф. Уменьшение показания и повтор даты подсвечиваются до сохранения.',13,'Regular','muted')],{layoutSizingHorizontal:'FILL',fills:fill('soft'),strokes:[]})
],[button('Импорт CSV'),button('Внести показания',true)],4800,0);flow.readings=readings;
await $fig.done();
return {screens:Object.fromEntries(Object.entries(flow).map(([k,v])=>[k,{id:v.node.id,name:v.node.name,width:v.node.width,height:v.node.height}]))};
