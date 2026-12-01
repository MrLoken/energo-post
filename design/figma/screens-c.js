const flow={};
const newbranch=screen('11 · Новое отделение','Отделения','Новое отделение','Сначала паспорт объекта, затем приборы и эксплуатация',[
 H('Этапы',[pill('01 · Паспорт'),text('02 · Приборы учёта',13,'Regular','muted'),text('03 · Ответственные',13,'Regular','muted')],{itemSpacing:T.s32}),
 card('Паспорт нового объекта',[H('Индекс и тип',[field('Почтовый индекс','141500',516),field('Тип объекта','Городское',516)],{itemSpacing:T.s24}),H('Регион и город',[field('Регион','Московская область',516),field('Город','Солнечногорск',516)],{itemSpacing:T.s24}),field('Адрес','ул. Центральная, 12',1056),H('Площадь и этажность',[field('Площадь, м²','240',336),field('Количество этажей','1',336),field('Посетителей в месяц','2 640',336)],{itemSpacing:T.s24}),H('Ответственные',[field('Режим работы','Пн–сб, 09:00–20:00',516),field('Ответственный','Мария Орлова',516)],{itemSpacing:T.s24}),H('Фотографии',[button('Загрузить фото'),text('JPG, PNG · до 1,3 МБ',12,'Regular','muted')]),H('Действия',[button('Отмена'),grow(),button('Создать отделение',true)],{layoutSizingHorizontal:'FILL'})],{layoutSizingHorizontal:'FILL'}),
 text('Пользовательские поля добавляются через «Справочники → Параметры».',12,'Regular','muted')
],[],3200,2960);flow.newbranch=newbranch;
const csv=screen('12 · Импорт CSV и проверка','Показания','Импорт показаний','Ошибки видны до записи. Пакет сохраняется целиком',[
 H('Порядок импорта',[pill('1 · Файл загружен'),pill('2 · Проверка строк'),text('3 · Сохранение',13,'Regular','muted')]),
 card('Загрузка файла',[sectionhead('Показания_ноябрь.csv',button('Скачать шаблон')),text('UTF-8 · разделитель «;» · 3 строки · 4 обязательных столбца',13,'Regular','muted'),H('Файл',[icon('book'),text('code; resource; day; value',16,'SemiBold'),grow(),button('Выбрать другой файл')],{layoutSizingHorizontal:'FILL',paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20,fills:fill('bg'),cornerRadius:T.r12})],{layoutSizingHorizontal:'FILL'}),
 card('Предпросмотр',[sectionhead('Одна строка требует исправления',pill('Не сохранено','amberBg')),text('Строка 3 · ОПС 141400 · Тепло',16,'Bold'),text('Новое накопительное показание 10 200 меньше предыдущего 10 213,164 Гкал.',14,'Regular','red',1040),H('Исправление',[field('Исправленное показание','10 228,296',400),grow(),button('Проверить заново',true)],{layoutSizingHorizontal:'FILL'}),text('Две остальные строки прошли проверку. До исправления пакет не записывается.',12,'Regular','muted')],{layoutSizingHorizontal:'FILL'}),
 H('Нижние действия',[button('Отмена'),grow(),button('К журналу показаний')],{layoutSizingHorizontal:'FILL'})
],[],4800,2960);flow.csv=csv;
// Mobile web, 390×844.
const mobile=(name,title,children,x)=>V(name,[
 H('Мобильная шапка',[icon('leaf',24),text('Энергоконтроль',15,'Bold'),grow(),icon('bell')],{width:390,height:64,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',paddingLeft:T.s20,paddingRight:T.s20,fills:fill('white')}),
 V('Мобильное содержимое',[text(title,25,'Bold'),...children],{width:390,layoutSizingHorizontal:'FIXED',paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20,itemSpacing:T.s20}),
 grow(),H('Мобильное меню',[V('Главная',[icon('grid'),text('Главная',10,'SemiBold','green')],{width:100,counterAxisAlignItems:'CENTER'}),V('Показания',[icon('meter'),text('Показания',10,'Medium','muted')],{width:100,counterAxisAlignItems:'CENTER'}),V('Работы',[icon('calendar'),text('Работы',10,'Medium','muted')],{width:100,counterAxisAlignItems:'CENTER'})],{width:390,height:72,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',primaryAxisAlignItems:'CENTER',fills:fill('white'),strokes:fill('line'),strokeTopWeight:1,strokeBottomWeight:0,strokeLeftWeight:0,strokeRightWeight:0})
],{x,y:4440,width:390,height:844,layoutSizingHorizontal:'FIXED',layoutSizingVertical:'FIXED',itemSpacing:0,fills:fill('bg'),clipsContent:true});
flow.mobilehome=mobile('13 · Мобильный / Отделение','Моё отделение',[
 text('ОПС 101000 · Москва',13,'Medium','muted'),
 card('Главное действие',[text('Передать показания',20,'Bold','white'),text('Ноябрь 2026 · осталось 2 дня',12,'Regular','lime'),button('Внести показания',true)],{width:350,layoutSizingHorizontal:'FIXED',fills:fill('forest'),strokes:[],paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20,itemSpacing:T.s12}),
 H('Состояние',[pill('4 ресурса'),pill('Данные за октябрь полные')],{itemSpacing:T.s8}),
 card('Сегодня',[text('Работы на сегодня',17,'Bold'),text('Уборка помещений',14,'SemiBold'),text('До 20:00 · Мария Орлова',12,'Regular','muted'),button('Отметить выполнение')],{width:350,layoutSizingHorizontal:'FIXED',paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20,itemSpacing:T.s12}),
 text('Ответственная: Мария Орлова',11,'Regular','muted')
],0);
flow.mobileentry=mobile('14 · Мобильный / Показание','Новое показание',[
 text('ОПС 101000 · Электроэнергия',12,'Medium','muted'),field('Дата','28.11.2026',350),field('Накопительное показание, кВт·ч','25 341,951',350),
 text('Предыдущее: 23 841,951 кВт·ч',12,'Regular','muted'),button('Прикрепить фото счётчика'),
 card('Результат расчёта',[text('1 500 кВт·ч',28,'SemiBold','green'),text('К начислению 10 875 ₽',15,'SemiBold'),text('Тариф 7,25 ₽ / кВт·ч',12,'Regular','muted')],{width:350,layoutSizingHorizontal:'FIXED',fills:fill('soft'),strokes:[],paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20,itemSpacing:T.s8}),
 button('Сохранить показание',true)
],550);
flow.success=mobile('15 · Мобильный / Готово','Показание принято',[
 V('Знак успеха',[icon('check',40)],{paddingTop:T.s24,paddingBottom:T.s24,paddingLeft:T.s24,paddingRight:T.s24,fills:fill('lime'),cornerRadius:T.r20}),text('Всё сохранено',24,'Bold'),text('ОПС 101000 · 28 ноября 2026',13,'Regular','muted'),
 card('Сохранённый результат',[text('Электроэнергия',13,'Medium','muted'),text('25 341,951 кВт·ч',23,'SemiBold'),text('Расход 1 500 кВт·ч',14),text('Начислено 10 875 ₽',14,'SemiBold','green')],{width:350,layoutSizingHorizontal:'FIXED',paddingTop:T.s20,paddingBottom:T.s20,paddingLeft:T.s20,paddingRight:T.s20}),button('Вернуться к отделению',true)
],1100);
await $fig.done();
return {screens:Object.fromEntries(Object.entries(flow).map(([k,v])=>[k,{id:v.node.id,name:v.node.name,width:v.node.width,height:v.node.height}]))};
