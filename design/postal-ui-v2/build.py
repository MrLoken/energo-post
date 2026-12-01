"""One source of truth for SVG review screens and an editable native Figma importer."""
from pathlib import Path
import json, math, html, re, zipfile
ROOT=Path(__file__).resolve().parent
PALETTES={
 'light':{'bg':'#F5F7FB','surface':'#FFFFFF','sidebar':'#FFFFFF','ink':'#202632','muted':'#657083','line':'#E6EAF1','subtle':'#F7F9FC','brand':'#0757D5','action':'#0757D5','brandSoft':'#ECF3FF','onBrand':'#FFFFFF','amber':'#B77513','amberSoft':'#FFF5E3','red':'#D34E57','redSoft':'#FDEEF0','purple':'#8573DC','cyan':'#41A9C8','chartSoft':'#DDEAFF','inactive':'#A1A9B7'},
 'dark':{'bg':'#0E1014','surface':'#181B21','sidebar':'#111419','ink':'#F0F2F7','muted':'#929BAA','line':'#2A2F39','subtle':'#1E222A','brand':'#75A7FF','action':'#2360CF','brandSoft':'#202F48','onBrand':'#FFFFFF','amber':'#E3AE51','amberSoft':'#352B1D','red':'#F07881','redSoft':'#38232A','purple':'#A193ED','cyan':'#58BDD9','chartSoft':'#2B4165','inactive':'#656E7D'}
}
# Portable vector assets, shared by SVG review and native Figma import.
ICONS=json.loads((ROOT/'icons.json').read_text())
SCENES=[]
class C:
 def __init__(self,items=None):self.items=items if items is not None else []
 def add(self,k,**v):self.items.append({'k':k,**v});return self.items[-1]
 def rect(self,x,y,w,h,fill='surface',stroke=None,r=0,**kw):return self.add('rect',x=x,y=y,w=w,h=h,fill=fill,stroke=stroke,r=r,**kw)
 def text(self,x,y,s,size=13,color='ink',weight=400,prop=None,**kw):return self.add('text',x=x,y=y,text=str(s),size=size,color=color,weight=weight,prop=prop,**kw)
 def icon(self,x,y,name,size=18,color='muted'):return self.add('icon',x=x,y=y,name=name,size=size,color=color)
 def path(self,d,fill=None,stroke=None,sw=1):return self.add('path',d=d,fill=fill,stroke=stroke,sw=sw)
 def group(self,x,y,w,h,name,component=None,target=None):
  g=self.add('group',x=x,y=y,w=w,h=h,name=name,component=component,target=target,items=[]);return C(g['items'])
 def button(self,x,y,w,label,primary=False,target=None,icon=None):
  c=self.group(x,y,w,36,'Кнопка / '+label,f'button-{w}-{primary}-{icon}',target)
  c.rect(0,0,w,36,'action' if primary else 'surface',None if primary else 'line',7)
  if icon:c.icon(12,9,icon,17,'onBrand' if primary else 'muted')
  c.text(36 if icon else 13,10,label,12,'onBrand' if primary else 'ink',600,'Label')
 def badge(self,x,y,label,tone='blue',w=None):
  w=w or round(len(label)*6.25+18);c=self.group(x,y,w,23,'Статус / '+label,f'badge-{tone}-{w}')
  c.rect(0,0,w,23,{'blue':'brandSoft','amber':'amberSoft','red':'redSoft','neutral':'subtle'}[tone],r=5)
  c.text(9,6,label,10,{'blue':'brand','amber':'amber','red':'red','neutral':'muted'}[tone],600,'Label')
 def panel(self,x,y,w,h,title,sub=None):
  c=self.group(x,y,w,h,title);c.rect(0,0,w,h,'surface','line',11);c.text(20,18,title,15,weight=600)
  if sub:c.text(20,42,sub,10,'muted')
  return c
 def field(self,x,y,w,label,value):
  c=self.group(x,y,w,72,'Поле / '+label,f'field-{w}')
  c.text(0,0,label,12,'muted',500,'Label');c.rect(0,24,w,40,'surface','line',7);c.text(12,37,value,13,'ink',400,'Value')
 def metric(self,x,y,w,label,value,caption,icon='chart',tone='muted'):
  c=self.group(x,y,w,112,'Показатель / '+label,f'metric-{w}-{tone}-{icon}')
  c.rect(0,0,w,112,'surface','line',11);c.text(18,17,label,11,'muted',500,'Label');c.icon(w-36,16,icon,17,'brand')
  c.text(18,39,value,28,'ink',600,'Value');c.text(18,84,caption,10,tone,400,'Caption')

def scene(key,name,w=1440,h=1040):
 s={'key':key,'name':name,'w':w,'h':h,'items':[]};SCENES.append(s);return C(s['items'])
NAV=[('overview','Мониторинг сети','grid'),('registry','Отделения','building'),('readings','Ресурсы и показания','meter'),('calendar','Работы и заявки','calendar'),('analytics','Аналитика','chart'),('documents','Документы','file'),('control','Центр внимания','bell')]
def shell(key,name,title,subtitle,active=None):
 c=scene(key,name);c.rect(0,0,1440,1040,'bg');c.rect(0,0,220,1040,'sidebar');c.rect(219,0,1,1040,'line')
 # A postal wordmark, rather than the generic ecology leaf.
 g=c.group(20,23,180,47,'Бренд / Почта России')
 g.rect(0,0,48,44,'action',r=5);g.text(6,8,'ПОЧТА',9,'onBrand',700);g.text(6,22,'РОССИИ',9,'onBrand',700)
 g.text(59,3,'Энергоучёт',14,'ink',600);g.text(59,25,'Почта России',10,'muted')
 c.rect(16,94,188,35,'subtle','line',7);c.icon(26,104,'search',15);c.text(48,105,'Поиск по сервису',11,'muted')
 c.text(22,156,'РАБОЧЕЕ ПРОСТРАНСТВО',9,'muted',600)
 for i,(target,label,ic) in enumerate(NAV):
  active_now=(active or key)==target;n=c.group(12,180+i*45,196,40,'Навигация / '+label,f'nav-{ic}-{active_now}',target)
  if active_now:n.rect(0,0,196,40,'brandSoft',r=7);n.rect(0,10,3,20,'brand',r=1)
  n.icon(14,11,ic,18,'brand' if active_now else 'muted');n.text(42,13,label,11,'brand' if active_now else 'ink',600 if active_now else 500,'Label')
 c.text(22,538,'УПРАВЛЕНИЕ',9,'muted',600)
 n=c.group(12,560,196,40,'Справочники',target='settings');n.icon(14,11,'sliders',18);n.text(42,13,'Справочники и доступ',11,'ink',500)
 c.rect(20,837,180,52,'subtle','line',8);c.text(33,850,'12 отделений',12,weight=600);c.text(33,870,'5 регионов · 3 712 м²',10,'muted')
 n=c.group(20,908,180,34,'Переключатель темы',target='@theme');n.rect(0,0,180,34,'subtle','line',7);n.icon(12,9,'moon',16);n.text(38,11,'Сменить тему',11,'muted',500);n.icon(153,10,'chev',14)
 c.rect(20,965,180,1,'line');c.rect(20,982,31,31,'brandSoft',r=16);c.text(27,992,'АМ',10,'brand',600);c.text(61,984,'Анна Миронова',11,weight=600);c.text(61,1003,'Администратор',10,'muted')
 c.rect(220,0,1220,64,'surface');c.rect(220,63,1220,1,'line');c.text(248,24,'Эксплуатация почтовой сети',11,'muted');c.icon(435,24,'right',13);c.text(458,24,'Энергоэффективность',11,'ink',500)
 c.rect(1062,17,238,31,'subtle','line',7);c.icon(1074,25,'building',14);c.text(1098,27,'Вся сеть · 12 отделений',10,'ink',500);c.icon(1275,26,'chev',12);c.icon(1328,24,'bell',18);c.rect(1370,17,32,32,'brandSoft',r=16);c.text(1377,28,'АМ',10,'brand',600)
 c.text(248,94,title,27,weight=600);c.text(248,133,subtitle,11,'muted')
 return c

def overview():
 c=shell('overview','01 · Мониторинг сети','Мониторинг сети','Потребление, затраты и состояние отделений в одном рабочем пространстве')
 c.button(1102,94,143,'Октябрь 2026',icon='calendar');c.button(1257,94,155,'Выгрузить CSV',target='analytics',icon='download')
 for x,l,v,cp,ic,tone in [(248,'Расходы на ресурсы','523 925 ₽','+8,9% к сентябрю','chart','amber'),(543,'Потенциал экономии','30 459 ₽','4 объяснимые рекомендации','bolt','brand'),(838,'Отделения с отклонениями','4 из 12','Требуют проверки потребления','building','amber'),(1133,'Полнота показаний','100%','Все 12 отделений передали данные','check','muted')]:c.metric(x,182,279,l,v,cp,ic,tone)
 p=c.panel(248,314,756,342,'Отклонения потребления','Рост физического расхода ресурса более чем на 20% к сентябрю')
 p.button(620,16,116,'Все 4 случая',target='control')
 p.rect(16,72,724,31,'subtle',r=5)
 for x,s in [(28,'Отделение / ресурс'),(307,'Рост'),(395,'Эффект, ₽/мес.'),(526,'Статус')]:p.text(x,82,s,10,'muted',500)
 rows=[('141400','Химки','Тепло','+63,5%','13 994','Не проверено','amber'),('422540','Зеленодольск','Электроэнергия','+63,5%','8 917','Назначено','blue'),('101000','Москва','Электроэнергия','+63,5%','6 332','В работе','blue'),('420111','Казань','Вода','+63,5%','1 216','Нужна сверка','neutral')]
 for i,(code,city,res,change,effect,status,tone) in enumerate(rows):
  r=p.group(16,105+i*57,724,57,'Отклонение / '+code,f'anomaly-row-{tone}', 'recommendation');r.rect(0,56,724,1,'line');r.rect(10,14,27,27,'brandSoft',r=6);r.icon(16,20,'heat' if res=='Тепло' else 'drop' if res=='Вода' else 'bolt',15,'brand');r.text(48,10,code+' · '+city,11,'ink',600,'Object');r.text(48,29,res,10,'muted',400,'Resource');r.text(291,20,change,11,'amber',600,'Change');r.text(379,20,effect+' ₽',11,'ink',600,'Effect');r.badge(510,16,status,tone);r.icon(688,20,'right',14)
 p=c.panel(1024,314,388,342,'Структура затрат','Все ресурсы · октябрь 2026')
 cx,cy,r=107,171,70;start=-math.pi/2
 for frac,color in [(.4354,'brand'),(.4656,'purple'),(.0523,'cyan'),(.0467,'amber')]:
  end=start+frac*2*math.pi-.025;x1=cx+r*math.cos(start);y1=cy+r*math.sin(start);x2=cx+r*math.cos(end);y2=cy+r*math.sin(end)
  p.path(f'M{x1:.3f} {y1:.3f} A{r} {r} 0 {int(frac>.5)} 1 {x2:.3f} {y2:.3f}',stroke=color,sw=18);start=end+.025
 p.text(81,148,'4',32,weight=600);p.text(79,188,'ресурса',10,'muted')
 for i,(s,v,color) in enumerate([('Электроэнергия','43,5%','brand'),('Тепло','46,6%','purple'),('Вода','5,2%','cyan'),('Газ','4,7%','amber')]):
  p.rect(208,111+i*34,7,7,color,r=2);p.text(223,107+i*34,s,10);p.text(318,107+i*34,v,10,weight=600)
 p.rect(20,277,348,1,'line');p.text(20,297,'Удельная стоимость',11,'muted');p.text(240,294,'141,14 ₽ / м²',16,weight=600)
 p=c.panel(248,676,756,322,'Динамика затрат','Май — октябрь 2026 · тыс. ₽')
 p.button(602,16,134,'Все ресурсы',target='analytics')
 vals=[476.432,501.529,466.498,451.75,480.918,523.925];names=['Май','Июн','Июл','Авг','Сен','Окт']
 for i in range(4):p.rect(56,87+i*49,669,1,'line');p.text(17,82+i*49,str(600-i*200),9,'muted')
 for i,(v,m) in enumerate(zip(vals,names)):
  x=88+i*109;y=234-v/600*147;p.rect(x,y,47,234-y,'chartSoft',r=4);p.rect(x,y,47,3,'brand',r=1);p.text(x+6,252,m,10,'muted')
  if i==5:p.badge(x-7,y-29,'523,9 тыс. ₽','blue',88)
 p.text(20,293,'Данные сверены по накопительным показаниям и сохранённым тарифам.',10,'muted')
 p=c.panel(1024,676,388,322,'Где сократить расходы','Рекомендации с понятным расчётом')
 r=p.group(16,72,356,146,'Рекомендация / Тепло',target='recommendation');r.rect(0,0,356,146,'brandSoft',r=8);r.icon(14,14,'heat',18,'brand');r.text(44,15,'Проверить тепловой узел',12,weight=600);r.text(14,47,'ОПС 141400 · Химки',10,'muted');r.text(14,69,'13 994 ₽ / мес.',24,'brand',600);r.text(14,105,'5,88 Гкал излишка × 2 380 ₽',10,'muted');r.icon(319,110,'right',16,'brand')
 p.text(20,239,'Сначала проверка причины, затем замер эффекта.',10,'muted');p.button(20,267,348,'Открыть рекомендации',target='analytics')
 c.text(248,1017,'Синтетические данные · октябрь 2026 · 4 ресурса · расчёты в рублях',9,'muted')

def registry():
 c=shell('registry','02 · Реестр отделений','Отделения','Паспорта объектов, ресурсы и эксплуатационные показатели')
 c.button(1239,94,173,'Добавить отделение',True,'newbranch',icon='plus');c.button(248,174,285,'Найти индекс или адрес',icon='search');c.button(545,174,177,'Все регионы');c.button(734,174,159,'Все типы');c.button(905,174,191,'Статус потребления');c.button(1257,174,155,'Экспорт CSV',target='analytics',icon='download')
 p=c.panel(248,230,1164,618,'Реестр объектов','12 отделений · 5 регионов · 3 712 м²')
 p.rect(16,72,1132,34,'subtle',r=5)
 headers=[(28,'Отделение'),(300,'Регион'),(532,'Тип'),(664,'Площадь'),(779,'Затраты за месяц'),(955,'Статус')]
 for x,s in headers:p.text(x,84,s,10,'muted',500)
 data=[('141400 · Химки','Московская область','Городское','368 м²','61 804 ₽',True),('101000 · Москва','Москва','Городское','180 м²','30 154 ₽',True),('190000 · Санкт-Петербург','Санкт-Петербург','Городское','227 м²','30 486 ₽',False),('420111 · Казань','Татарстан','Городское','274 м²','37 796 ₽',True),('119019 · Москва','Москва','Городское','321 м²','42 666 ₽',False),('188300 · Гатчина','Ленинградская область','Городское','415 м²','55 738 ₽',False),('140000 · Люберцы','Московская область','Городское','462 м²','62 992 ₽',False)]
 for i,row in enumerate(data):
  r=p.group(16,107+i*61,1132,61,'Отделение / '+row[0],f'branch-row-{row[5]}','detail');r.rect(0,60,1132,1,'line');r.icon(12,22,'building',18,'brand')
  for j,(x,v) in enumerate(zip([44,284,516,648,763],row[:5])):r.text(x,24,v,11,'ink',600 if j==0 else 400,'C'+str(j))
  r.badge(939,19,'Перерасход' if row[5] else 'В пределах базы','amber' if row[5] else 'neutral');r.icon(1098,24,'right',13)
 p.text(28,574,'Показано 7 из 12',10,'muted');p.button(1010,560,44,'1');p.button(1064,560,44,'2')
 c.text(248,879,'Карточка отделения объединяет паспорт, счётчики, работы, документы и пользовательские параметры.',12,'muted')

def detail():
 c=shell('detail','03 · Карточка отделения','141400 · Химки','Московская область · ул. Московская, 14','registry')
 c.button(1229,94,183,'Внести показания',True,'entry');c.badge(248,175,'Паспорт');c.button(345,169,105,'Ресурсы',target='readings');c.button(462,169,96,'Работы',target='calendar');c.button(570,169,122,'Документы',target='documents');c.badge(1264,175,'Перерасход тепла','amber',148)
 p=c.panel(248,229,756,286,'Паспорт отделения');p.button(604,15,132,'Редактировать',target='newbranch')
 for x,y,l,v in [(20,73,'Площадь','368 м²'),(260,73,'Этажность','1 этаж'),(500,73,'Посетителей / мес.','4 048'),(20,159,'Тип объекта','Городское'),(260,159,'Режим работы','Пн–сб, 09:00–20:00'),(500,159,'Ответственный','Мария Орлова')]:p.text(x,y,l,10,'muted');p.text(x,y+25,v,20 if y==73 else 12,weight=600)
 p.text(20,252,'Оборудование: электросчётчик · тепловой узел · водомер',11,'muted')
 p=c.panel(1024,229,388,286,'План отделения','Синтетическая схема объекта');p.rect(22,83,344,158,'subtle','line',5);p.rect(23,84,210,156,'brandSoft');p.rect(233,84,1,156,'line');p.rect(234,160,131,1,'line');p.text(48,151,'Зал обслуживания',12,'brand',600);p.text(271,117,'Склад',11);p.text(257,193,'Технический узел',10)
 for x,l,v,cap,ic in [(248,'Тепло на м²','0,041 Гкал','15,132 Гкал ÷ 368 м²','heat'),(644,'Тепло на посетителя','0,0037 Гкал','15,132 Гкал ÷ 4 048 посетителей','chart'),(1040,'Затраты за октябрь','61 804 ₽','Все 4 ресурса','meter')]:c.metric(x,535,372,l,v,cap,ic)
 p=c.panel(248,667,1164,230,'Потребление тепла выше базы','Октябрь 2026 к сентябрю · полные сопоставимые периоды');p.badge(1028,18,'+63,5%','amber',115);p.text(20,83,'15,132 Гкал против 9,252 Гкал',22,weight=600);p.text(20,124,'Проверьте режим отопления и настройки теплового узла. Часть роста может объясняться погодой.',12,'muted');p.text(20,173,'Потенциал: 13 994 ₽ / мес.',22,'brand',600);p.button(942,168,202,'Посмотреть расчёт',True,'recommendation')

def readings():
 c=shell('readings','04 · Ресурсы и показания','Ресурсы и показания','Показания, тарифы и начисления с проверкой до сохранения')
 c.button(1065,94,149,'Импорт CSV',target='csv',icon='download');c.button(1226,94,186,'Внести показания',True,'entry',icon='plus')
 for x,l,v,cp,ic in [(248,'Период учёта','Октябрь 2026','Полные календарные месяцы','calendar'),(644,'Полнота данных','12 из 12','Все объекты передали показания','check'),(1040,'Ресурсы','4','Электроэнергия · тепло · вода · газ','meter')]:c.metric(x,182,372,l,v,cp,ic)
 c.button(248,318,200,'Все отделения');c.button(460,318,177,'Все ресурсы');c.button(649,318,168,'Октябрь 2026',icon='calendar');c.button(1257,318,155,'Выгрузить CSV',icon='download')
 p=c.panel(248,374,1164,443,'Журнал показаний','48 записей за период')
 headers=[(28,'Дата'),(159,'Отделение'),(324,'Ресурс'),(565,'Показание'),(754,'Расход'),(945,'Стоимость')]
 p.rect(16,72,1132,34,'subtle',r=5)
 for x,s in headers:p.text(x,84,s,10,'muted',500)
 rows=[['31.10.2026','ОПС 101000','Электроэнергия','23 841,951','2 247,8 кВт·ч','16 296,55 ₽'],['31.10.2026','ОПС 141400','Тепло','10 213,164','15,132 Гкал','36 014,16 ₽'],['31.10.2026','ОПС 420111','Вода','10 642,890','60,225 м³','3 131,70 ₽'],['31.10.2026','ОПС 190000','Электроэнергия','25 971,810','1 861,4 кВт·ч','13 495,15 ₽'],['31.10.2026','ОПС 119019','Газ','12 430,560','260,01 м³','2 184,08 ₽']]
 for i,row in enumerate(rows):
  r=p.group(16,107+i*57,1132,57,'Показание / '+str(i),'reading-row','entry');r.rect(0,56,1132,1,'line')
  for j,((x,_),v) in enumerate(zip(headers,row)):r.text(x-16,21,v,11,'ink',600 if j==5 else 400,'C'+str(j))
 p.text(28,412,'Расход = разность соседних показаний · стоимость = расход × сохранённый тариф',10,'muted')

def entry():
 c=shell('entry','05 · Внести показание','Внести показание','Потребление и стоимость рассчитываются сразу','readings')
 c.badge(248,175,'Вручную');c.button(351,169,132,'Импорт CSV',target='csv');c.button(495,169,158,'Фото счётчика')
 p=c.panel(248,229,724,563,'Данные прибора учёта','ОПС 101000 · Москва')
 p.field(20,82,684,'Отделение','101000 · Москва, ул. Мясницкая, 26');p.field(20,166,684,'Ресурс','Электроэнергия · кВт·ч');p.field(20,250,330,'Дата показания','28.11.2026');p.field(374,250,330,'Накопительное показание','25 341,951');p.text(20,339,'Предыдущее: 23 841,951 кВт·ч · 31.10.2026',11,'muted');p.text(20,385,'Тариф начисления',11,'muted');p.text(20,409,'7,25 ₽ / кВт·ч',22,weight=600);p.rect(20,466,684,1,'line');p.button(20,490,99,'Отмена',target='readings');p.button(468,490,236,'Проверить и сохранить',True,'readings')
 p=c.panel(992,229,420,250,'Предварительный расчёт');p.text(20,70,'10 875 ₽',40,'brand',600);p.text(20,127,'1 500 кВт·ч × 7,25 ₽',14,weight=500);p.text(20,165,'25 341,951 − 23 841,951 = 1 500 кВт·ч',11,'muted');p.badge(20,202,'Значение больше предыдущего','blue',250)
 p=c.panel(992,499,420,210,'Проверки перед сохранением')
 for i,s in enumerate(['Повтор даты и прибора','Уменьшение показания','Необычный рост потребления']):p.icon(20,69+i*32,'check',16,'brand');p.text(47,72+i*32,s,12)
 p.text(20,176,'При аномалии сначала сверяем показания.',10,'muted')

def calendar(done=False):
 key='completed' if done else 'calendar';c=shell(key,'16 · Работа выполнена' if done else '06 · Работы и заявки','Работа выполнена' if done else 'Работы и заявки','Уборки, обслуживание, поверки и ремонты под контролем','calendar')
 c.button(1205,94,207,'Назначить работу',True,'recommendation',icon='plus');c.badge(248,175,'Календарь');c.button(367,169,111,'Журнал');c.button(490,169,184,'Все отделения');c.button(686,169,188,'Все исполнители');c.button(1233,169,179,'Ноябрь 2026',icon='calendar')
 p=c.panel(248,229,1164,485,'Ноябрь 2026');colw=160
 for i,n in enumerate(['Пн','Вт','Ср','Чт','Пт','Сб','Вс']):p.text(22+i*colw,59,n,10,'muted',600)
 for i in range(42):
  day=i-5
  if not 1<=day<=30:continue
  x=18+(i%7)*colw;y=82+(i//7)*62;r=p.group(x,y,152,55,'День / '+str(day),f'day-{day in [28,30]}','calendar');r.rect(0,0,152,55,'brandSoft' if day==28 else 'subtle',r=5);r.text(10,10,str(day),11,'brand' if day==28 else 'ink',600,'Day')
  if day in [28,30]:r.text(10,32,'2 работы' if day==28 else '1 работа',9,'brand',500,'Work')
 p=c.panel(248,734,1164,237,'Ближайшие работы');p.button(928,15,216,'Отметить выполнение',True,'completed')
 for i,row in enumerate([['Проверка теплового узла','141400 · Химки','30 ноября','Павел Котов'],['Поверка счётчика воды','420111 · Казань','28 ноября','Анна Захарова']]):
  r=p.group(16,65+i*70,1132,70,'Работа / '+row[0],f'task-row-{i}-{done}', 'recommendation');r.rect(0,69,1132,1,'line')
  for j,(x,s) in enumerate(zip([12,373,571,731],row)):r.text(x,24,'28 ноября' if done and i==0 and j==2 else s,11,'ink',600 if j==0 else 400,'C'+str(j))
  r.badge(954,19,'Выполнено' if done and i==0 else 'Запланировано','blue' if done and i==0 else 'neutral',155)

def analytics():
 c=shell('analytics','07 · Аналитика сети','Аналитика сети','Сравнивайте объекты и периоды на сопоставимой базе')
 for x,w,s in [(248,160,'Вся сеть'),(420,160,'Тепло'),(592,169,'Октябрь 2026'),(883,179,'Сентябрь 2026')]:c.button(x,174,w,s)
 c.text(777,186,'сравнить с',11,'muted');c.button(1257,174,155,'Отчёт CSV',icon='download')
 for x,l,v,cp,ic in [(248,'Экономический потенциал','30 459 ₽','Сумма выявленного перерасхода','bolt'),(644,'Сопоставимые объекты','12 из 12','Показания на границах месяцев','check'),(1040,'Рост тепла · Химки','+63,5%','15,132 против 9,252 Гкал','heat')]:c.metric(x,230,372,l,v,cp,ic)
 p=c.panel(248,362,1164,333,'Сравнение отделений','Удельное потребление тепла · Гкал / м² · октябрь 2026');p.badge(1005,18,'На м²','blue',140)
 for i,(n,v,color) in enumerate([('141400 · Химки',.0411,'amber'),('101000 · Москва',.0261,'brand'),('420111 · Казань',.0262,'brand'),('190000 · Санкт-Петербург',.0257,'brand')]):
  y=96+i*51;p.text(20,y+6,n,12,weight=500);p.rect(305,y,662,28,'subtle',r=5);p.rect(305,y,662*v/.045,28,color,r=5);p.text(993,y+7,str(v).replace('.',','),12,color,600)
 p.text(20,306,'Сравнение учитывает площадь. Погоду, посещаемость и режим работы проверяем отдельно.',10,'muted')
 p=c.panel(248,715,1164,221,'Приоритетная проверка');p.text(20,66,'Химки · настройки теплового узла',20,weight=600);p.text(20,105,'Излишек 5,88 Гкал × 2 380 ₽ = 13 994,40 ₽ / месяц',15,'brand',600);p.text(20,144,'Это оценка при возврате к базе. Для подтверждения причины нужна проверка на объекте.',11,'muted');p.button(941,157,202,'Разобрать причину',True,'recommendation')

def recommendation():
 c=shell('recommendation','08 · Расчёт экономии','Проверить тепловой узел','ОПС 141400 · Химки · рекомендация по данным октября','analytics');c.badge(248,175,'Тепло');c.badge(329,175,'Требует проверки','amber',150);c.button(1232,94,180,'Все рекомендации',target='analytics')
 p=c.panel(248,229,744,503,'Почему появилась рекомендация')
 for i,s in enumerate(['В октябре отделение использовало 15,132 Гкал тепла.','В сентябре — 9,252 Гкал. Оба периода полные.']):p.text(20,71+i*25,s,13)
 p.rect(20,141,704,102,'brandSoft',r=8);p.text(38,159,'15,132 − 9,252 = 5,88 Гкал',23,weight=600);p.text(38,199,'5,88 × 2 380 ₽ = 13 994,40 ₽',23,'brand',600)
 p.text(20,275,'Возможные причины',14,weight=600)
 for i,s in enumerate(['Завышена температура подачи','Отопление работает вне графика','Изменились погода или режим отделения']):p.text(20,311+i*28,'• '+s,12,'muted')
 p.rect(20,411,704,1,'line');p.text(20,433,'Оценка не гарантирует экономию. Эффект подтверждается замером после работ.',10,'muted')
 p=c.panel(1012,229,400,503,'Назначить проверку');p.field(20,71,360,'Вид работ','Проверка теплового узла');p.field(20,158,360,'Исполнитель','Павел Котов');p.field(20,245,360,'Срок выполнения','30.11.2026');p.button(20,351,360,'Назначить проверку',True,'calendar');p.text(20,416,'В заявку попадут объект, расчёт и причина.',10,'muted')
 p=c.panel(248,752,1164,191,'Сценарий экономии','Если устранить половину выявленного перерасхода');p.rect(20,113,726,6,'line',r=3);p.rect(20,113,363,6,'brand',r=3);p.rect(371,104,24,24,'surface','brand',12,sw=3);p.badge(780,103,'50%','blue',58);p.text(883,94,'6 997 ₽ / мес.',28,'brand',600)

def settings():
 c=shell('settings','09 · Справочники и доступ','Справочники и доступ','Структура карточек и правила работы настраиваются без разработчика')
 for x,w,s in [(248,150,'Типы объектов'),(410,156,'Оборудование'),(578,181,'Ресурсы и тарифы'),(771,144,'Виды работ')]:c.button(x,174,w,s)
 c.badge(928,180,'Параметры','blue',115);c.button(1211,174,201,'Добавить параметр',True,'parameter',icon='plus')
 p=c.panel(248,230,1164,363,'Параметры карточки отделения','Четыре поддерживаемых типа значений')
 for i,(n,t,g) in enumerate([('Дата обследования','Дата','Паспорт объекта'),('Наличие LED-освещения','Да / нет','Энергоэффективность'),('Класс энергоэффективности','Текст','Энергоэффективность'),('Количество рабочих мест','Число','Паспорт объекта')]):
  r=p.group(16,75+i*63,1132,63,'Параметр / '+n,'parameter-row','parameter');r.rect(0,62,1132,1,'line');r.text(12,13,n,12,'ink',600,'Name');r.text(12,34,g,10,'muted',400,'Group');r.badge(495,18,t,'neutral',110);r.button(989,13,119,'Изменить',target='parameter')
 p=c.panel(248,613,744,346,'Ролевая модель')
 for i,(n,a) in enumerate([('Сотрудник отделения','Свой объект · показания и выполнение'),('Руководитель','Сеть · отчёты и аналитика'),('Служба эксплуатации','Работы · подрядчики и выполнение'),('Региональный менеджер','Регион · объекты и потребление'),('Администратор','Вся сеть · справочники и доступ')]):p.text(20,69+i*52,n,12,weight=600);p.text(282,70+i*52,a,11,'muted')
 p=c.panel(1012,613,400,346,'Интеграции и обмен');p.icon(20,70,'file',22,'brand');p.text(56,74,'CSV для Excel',13,weight=600);p.text(20,116,'Выгрузка отбора и шаблон массового импорта.',11,'muted');p.text(20,168,'Открытый API',14,'brand',600);p.text(20,203,'Задел для 1С и систем учёта. OpenAPI.',11,'muted');p.button(20,279,360,'Перейти к документам',target='documents')

def parameter():
 c=shell('parameter','10 · Новый параметр','Новый параметр','Добавьте поле — оно появится в карточках отделений','settings')
 p=c.panel(248,182,724,584,'Настройки поля');p.field(20,74,684,'Название','Наличие LED-освещения');p.text(20,170,'Тип значения',12,'muted');
 for x,w,s in [(20,115,'Текст'),(147,115,'Число'),(274,115,'Дата')]:p.button(x,199,w,s)
 p.badge(407,205,'Да / нет','blue',110);p.field(20,265,684,'Группа полей','Энергоэффективность');p.field(20,353,684,'Подсказка сотруднику','Все ли светильники заменены на LED?');p.badge(20,449,'Необязательное поле','neutral',170);p.button(20,514,99,'Отмена',target='settings');p.button(476,514,228,'Создать параметр',True,'settings')
 p=c.panel(992,182,420,332,'Предпросмотр карточки');p.text(20,75,'Энергоэффективность',18,weight=600);p.text(20,122,'Наличие LED-освещения',13,weight=500);p.badge(20,158,'Да','blue',62);p.button(94,151,68,'Нет');p.button(174,151,135,'Не задано');p.text(20,218,'Все ли светильники заменены на LED?',11,'muted');p.text(20,277,'Изменение применяется ко всем отделениям.',10,'muted')

def newbranch():
 c=shell('newbranch','11 · Новое отделение','Новое отделение','Паспорт объекта — основа учёта ресурсов и эксплуатации','registry')
 c.badge(248,175,'01 · Паспорт');c.text(406,181,'02 · Приборы учёта',12,'muted');c.text(607,181,'03 · Ответственные',12,'muted')
 p=c.panel(248,229,1164,652,'Паспорт объекта')
 for x,y,w,l,v in [(20,75,550,'Почтовый индекс','141500'),(594,75,550,'Тип объекта','Городское'),(20,163,550,'Регион','Московская область'),(594,163,550,'Город','Солнечногорск'),(20,251,1124,'Адрес','ул. Центральная, 12'),(20,339,358,'Площадь, м²','240'),(402,339,358,'Этажность','1'),(784,339,360,'Посетителей / месяц','2 640'),(20,427,550,'Режим работы','Пн–сб, 09:00–20:00'),(594,427,550,'Ответственный','Мария Орлова')]:p.field(x,y,w,l,v)
 p.button(20,526,167,'Загрузить фото');p.text(205,539,'JPG, PNG · до 1,3 МБ',11,'muted');p.button(20,596,99,'Отмена',target='registry');p.button(922,596,222,'Создать отделение',True,'registry')

def csv():
 c=shell('csv','12 · Импорт CSV','Импорт показаний','Строки проверяются до записи. Пакет сохраняется целиком','readings');c.badge(248,175,'1 · Файл загружен');c.badge(432,175,'2 · Проверка');c.text(586,181,'3 · Сохранение',12,'muted')
 p=c.panel(248,229,1164,200,'Показания_ноябрь.csv','UTF-8 · разделитель «;» · 3 строки · 4 обязательных столбца');p.button(930,15,214,'Скачать шаблон',icon='download');p.rect(20,84,1124,82,'subtle','line',8);p.icon(38,112,'file',24,'brand');p.text(84,107,'code; resource; day; value',15,weight=500);p.text(84,135,'Индекс · название ресурса · дата · накопительное показание',11,'muted')
 p=c.panel(248,449,1164,322,'Одна строка требует исправления');p.badge(994,17,'Не сохранено','amber',150);p.text(20,76,'Строка 3 · ОПС 141400 · Тепло',17,weight=600);p.text(20,118,'Новое показание 10 200 меньше предыдущего 10 213,164 Гкал.',13,'red');p.field(20,164,470,'Исправленное накопительное показание','10 228,296');p.button(934,190,210,'Проверить заново',True,'entry');p.text(20,276,'Другие строки прошли проверку. До исправления пакет не записывается.',11,'muted');c.button(1213,799,199,'К журналу показаний',target='readings')

def documents():
 c=shell('documents','17 · Документы и отчёты','Документы и отчёты','Квитанции, акты подрядчиков и выгрузки по отделениям')
 c.button(1212,94,200,'Добавить документ',True,icon='plus');c.button(248,174,278,'Поиск по названию',icon='search');c.button(538,174,180,'Все отделения');c.button(730,174,176,'Все типы');c.button(918,174,164,'Октябрь 2026',icon='calendar')
 p=c.panel(248,230,1164,466,'Документы сети','Синтетические примеры документов · 4 записи');p.rect(16,72,1132,34,'subtle',r=5)
 for x,s in [(28,'Название'),(515,'Отделение'),(730,'Дата'),(863,'Тип'),(1030,'Статус')]:p.text(x,84,s,10,'muted')
 for i,(n,b,d,t,s) in enumerate([('Расходы сети · октябрь 2026.csv','Вся сеть','28.11.2026','Отчёт','Готов'),('Акт проверки теплового узла.pdf','141400 · Химки','28.11.2026','Акт работ','Подписан'),('Квитанция за электроэнергию.pdf','101000 · Москва','03.11.2026','Квитанция','Сверено'),('Журнал поверки водомера.pdf','420111 · Казань','28.11.2026','Поверка','На проверке')]):
  r=p.group(16,107+i*73,1132,73,'Документ / '+n,'document-row');r.rect(0,72,1132,1,'line');r.icon(13,26,'file',20,'brand')
  for j,(x,v) in enumerate(zip([48,499,714,847],[n,b,d,t])):r.text(x,29,v,11,'ink',500 if j==0 else 400,'C'+str(j))
  r.badge(1010,24,s,'neutral',108)
 p.text(28,429,'Нормативная база: 261-ФЗ · ГОСТ Р ИСО 50001. Документы доступны в разрезе объекта и периода.',10,'muted')

def mobile(key,title):
 c=scene(key,{'mobilehome':'13 · Мобильный / Отделение','mobileentry':'14 · Мобильный / Показание','success':'15 · Мобильный / Сохранено'}[key],390,844)
 c.rect(0,0,390,844,'bg');c.rect(0,0,390,64,'surface');c.rect(20,16,34,32,'action',r=5);c.text(24,23,'ПОЧТА',6,'onBrand',700);c.text(24,33,'РОССИИ',6,'onBrand',700);c.text(65,26,'Энергоучёт',14,weight=600);c.icon(347,24,'bell',18);c.text(20,90,title,24,weight=600)
 c.rect(0,772,390,72,'surface');c.rect(0,772,390,1,'line')
 for i,(k,l,ic) in enumerate([('mobilehome','Главная','grid'),('mobileentry','Показания','meter'),('mobilehome','Работы','calendar')]):
  n=c.group(20+i*122,782,108,52,'Мобильное меню / '+l,target=k);n.icon(44,0,ic,19,'brand' if k==key else 'muted');n.text(25,28,l,10,'brand' if k==key else 'muted')
 n=c.group(302,88,68,31,'Тема',target='@theme');n.rect(0,0,68,31,'surface','line',7);n.icon(26,7,'moon',16)
 return c

def mobiles():
 c=mobile('mobilehome','Моё отделение');c.text(20,130,'ОПС 101000 · Москва',12,'muted')
 p=c.panel(20,172,350,176,'Показания за ноябрь','До окончания периода осталось 2 дня');p.button(20,100,310,'Внести показания',True,'mobileentry',icon='plus');c.badge(20,368,'4 ресурса');c.badge(129,368,'Октябрь закрыт','neutral',154)
 p=c.panel(20,414,350,211,'Работы на сегодня');p.text(20,70,'Уборка помещений',14,weight=600);p.text(20,102,'До 20:00 · Мария Орлова',11,'muted');p.button(20,150,310,'Отметить выполнение',target='mobilehome');c.text(20,650,'Ответственная: Мария Орлова',11,'muted')
 c=mobile('mobileentry','Новое показание');c.text(20,132,'ОПС 101000 · Электроэнергия',11,'muted');c.field(20,173,350,'Дата','28.11.2026');c.field(20,263,350,'Накопительное показание, кВт·ч','25 341,951');c.text(20,348,'Предыдущее: 23 841,951 кВт·ч',11,'muted');c.button(20,381,350,'Прикрепить фото счётчика',icon='plus')
 p=c.panel(20,439,350,152,'Расчёт начисления');p.text(20,56,'1 500 кВт·ч',27,'brand',600);p.text(20,100,'К начислению 10 875 ₽',13,weight=600);p.text(20,126,'Тариф 7,25 ₽ / кВт·ч',10,'muted');c.button(20,615,350,'Сохранить показание',True,'success')
 c=mobile('success','Показание принято');c.rect(20,157,64,64,'brandSoft',r=16);c.icon(35,172,'check',34,'brand');c.text(20,249,'Всё сохранено',25,weight=600);c.text(20,292,'ОПС 101000 · 28 ноября 2026',12,'muted');p=c.panel(20,337,350,205,'Электроэнергия');p.text(20,60,'25 341,951 кВт·ч',25,weight=600);p.text(20,108,'Расход: 1 500 кВт·ч',13);p.text(20,143,'Начислено: 10 875 ₽',13,'brand',600);c.button(20,568,350,'Вернуться к отделению',True,'mobilehome')

for f in [overview,registry,detail,readings,entry,calendar,analytics,recommendation,settings,parameter,newbranch,csv,mobiles,documents]:f()
calendar(True)
from additions import extend
extend(C, shell, SCENES)
from auth import extend_auth
extend_auth(C, scene, shell, SCENES)
SCENES.sort(key=lambda s:int(re.match(r'\d+',s['name']).group()))

# SVG serialization keeps text as text, vector charts and named groups.
def svg_items(items,palette):
 out=[];cl=lambda x:palette.get(x,x) if x else 'none';e=lambda s:html.escape(str(s),quote=True)
 for n in items:
  k=n['k']
  if k=='group':out.append(f'<g id="{e(n["name"])}" transform="translate({n["x"]} {n["y"]})">'+svg_items(n['items'],palette)+'</g>')
  elif k=='rect':out.append(f'<rect x="{n["x"]}" y="{n["y"]}" width="{n["w"]}" height="{n["h"]}" rx="{n["r"]}" fill="{cl(n["fill"])}" stroke="{cl(n["stroke"])}" stroke-width="{n.get("sw",1)}"/>')
  elif k=='text':out.append(f'<text x="{n["x"]}" y="{n["y"]+n["size"]*.82}" fill="{cl(n["color"])}" font-size="{n["size"]}" font-weight="{n["weight"]}">{e(n["text"])}</text>')
  elif k=='path':out.append(f'<path d="{n["d"]}" fill="{cl(n["fill"])}" stroke="{cl(n["stroke"])}" stroke-width="{n["sw"]}"/>')
  elif k=='icon':out.append(f'<svg x="{n["x"]}" y="{n["y"]}" width="{n["size"]}" height="{n["size"]}" viewBox="0 0 24 24" fill="none" stroke="{cl(n["color"])}" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round">{ICONS[n["name"]]}</svg>')
 return ''.join(out)
def hotspots(items,dx=0,dy=0):
 result=[]
 for n in items:
  if n['k']=='group':
   x,y=dx+n['x'],dy+n['y']
   if n.get('target'):result.append({'x':x,'y':y,'w':n['w'],'h':n['h'],'target':n['target'],'label':n['name']})
   result+=hotspots(n['items'],x,y)
 return result
SVG={};HOT={}
for s in SCENES:
 HOT[s['key']]=hotspots(s['items'])
 for theme,palette in PALETTES.items():
  svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{s["w"]}" height="{s["h"]}" viewBox="0 0 {s["w"]} {s["h"]}" font-family="Inter, -apple-system, BlinkMacSystemFont, Arial, sans-serif">'+svg_items(s['items'],palette)+'</svg>'
  SVG[s['key']+'-'+theme]=svg;(ROOT/'screens'/f'{s["key"]}-{theme}.svg').write_text(svg)
DATA={'scenes':SCENES,'palettes':PALETTES,'icons':ICONS,'hotspots':HOT}
(ROOT/'design-data.json').write_text(json.dumps(DATA,ensure_ascii=False,separators=(',',':')))
TEMPLATE=(ROOT/'review-template.html').read_text()
TEMPLATE=TEMPLATE.replace('__SCENES__',json.dumps([{k:s[k] for k in ['key','name','w','h']} for s in SCENES],ensure_ascii=False)).replace('__SVG__',json.dumps(SVG,ensure_ascii=False).replace('</',chr(60)+chr(92)+'/')).replace('__HOT__',json.dumps(HOT,ensure_ascii=False))
(ROOT/'index.html').write_text(TEMPLATE)
plugin=(ROOT/'plugin-runtime.js').read_text();(ROOT/'plugin'/'code.js').write_text('const DESIGN='+json.dumps(DATA,ensure_ascii=False,separators=(',',':'))+';\n'+plugin)
(ROOT/'plugin'/'manifest.json').write_text(json.dumps({'name':'Почта · Энергоучёт · Light & Dark','api':'1.0.0','main':'code.js','editorType':['figma'],'documentAccess':'dynamic-page','networkAccess':{'allowedDomains':['none']}},ensure_ascii=False,indent=2))
print(f'{len(SCENES)} screens × 2 themes; {sum(len(v) for v in HOT.values())*2} prototype hotspots')

light=SVG['overview-light'];dark=SVG['overview-dark']
comparison='<svg xmlns="http://www.w3.org/2000/svg" width="2000" height="798" viewBox="0 0 2000 798" font-family="Arial,sans-serif"><rect width="2000" height="798" fill="#E9EDF3"/><text x="30" y="43" font-size="24" font-weight="600" fill="#202632">Светлая тема</text><text x="1020" y="43" font-size="24" font-weight="600" fill="#202632">Тёмная тема</text><g transform="translate(30 73) scale(.6527778)">'+light+'</g><g transform="translate(1020 73) scale(.6527778)">'+dark+'</g></svg>'
(ROOT/'comparison.svg').write_text(comparison)

# Browser-friendly SVG sheets and reproducible delivery archives.
def export_sheet(selected, filename, heading, caption):
 parts=[];cellw=1540;cellh=1160;top=170;pad=50
 for i,scene_spec in enumerate(selected):
  for j,theme in enumerate(PALETTES):
   n=i*2+j;x=pad+(n%4)*cellw;y=top+(n//4)*cellh
   title=('Светлая · ' if theme=='light' else 'Тёмная · ')+scene_spec['name']
   parts.append(f'<g id="{html.escape(title,quote=True)}" transform="translate({x} {y})"><text x="0" y="-18" font-size="22" font-family="Arial,sans-serif" font-weight="600" fill="#414B5B">{html.escape(title)}</text>{SVG[scene_spec["key"]+"-"+theme]}</g>')
 rows=(len(parts)+3)//4;w=pad*2+cellw*4-100;h=top+rows*cellh
 data=f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}"><rect width="{w}" height="{h}" fill="#E9EDF3"/><text x="50" y="65" font-size="40" font-family="Arial,sans-serif" font-weight="700" fill="#202632">{html.escape(heading)}</text><text x="50" y="112" font-size="24" font-family="Arial,sans-serif" fill="#657083">{html.escape(caption)}</text>{"".join(parts)}</svg>'
 (ROOT/filename).write_text(data)
export_sheet(SCENES,'figma-browser-import.svg','ПОЧТА / ЭНЕРГОУЧЁТ',f'{len(SCENES)} экрана · светлая и тёмная темы')
auth_scenes=[s for s in SCENES if s['key'].startswith('auth-')]
export_sheet(auth_scenes,'figma-registration.svg','ПОЧТА / РЕГИСТРАЦИЯ',f'{len(auth_scenes)} экранов · пять ролей · светлая и тёмная темы')
for zipname,filename in [('figma-browser-import.zip','figma-browser-import.svg'),('figma-registration.zip','figma-registration.svg')]:
 with zipfile.ZipFile(ROOT.parent/zipname,'w',zipfile.ZIP_DEFLATED) as z:z.write(ROOT/filename,filename)
with zipfile.ZipFile(ROOT.parent/'postal-ui-v2.zip','w',zipfile.ZIP_DEFLATED) as z:
 for f in sorted(ROOT.rglob('*')):
  if f.is_file() and '__pycache__' not in f.parts:z.write(f,Path('postal-ui-v2')/f.relative_to(ROOT))
