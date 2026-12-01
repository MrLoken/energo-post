"""Database, synthetic network and metering calculations."""
import calendar
import datetime as dt
import json
import math
import sqlite3
from collections import defaultdict
from contextlib import closing
from decimal import Decimal, ROUND_HALF_UP

ROLES = {
    "admin": ("Администратор", "Анна Миронова", {"branch", "reading", "task", "catalog"}),
    "staff": ("Сотрудник отделения", "Мария Орлова", {"reading", "complete"}),
    "head": ("Руководитель", "Ирина Соколова", set()),
    "service": ("Служба эксплуатации", "Павел Котов", {"task", "complete"}),
    "region": ("Региональный менеджер", "Алексей Волков", {"branch", "reading", "task"}),
}
SCHEMA = """
CREATE TABLE IF NOT EXISTS catalog(id INTEGER PRIMARY KEY, kind TEXT NOT NULL, name TEXT NOT NULL, unit TEXT NOT NULL DEFAULT '', rate REAL NOT NULL DEFAULT 0, dtype TEXT NOT NULL DEFAULT 'text', UNIQUE(kind,name));
CREATE TABLE IF NOT EXISTS branch(id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE, city TEXT NOT NULL, region TEXT NOT NULL, address TEXT NOT NULL, area REAL NOT NULL, floors INTEGER NOT NULL, hours TEXT NOT NULL, person TEXT NOT NULL, visitors INTEGER NOT NULL, type_id INTEGER NOT NULL REFERENCES catalog, photo TEXT NOT NULL DEFAULT '', equipment TEXT NOT NULL DEFAULT '[]', params TEXT NOT NULL DEFAULT '{}');
CREATE TABLE IF NOT EXISTS reading(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL REFERENCES branch, resource_id INTEGER NOT NULL REFERENCES catalog, day TEXT NOT NULL, value REAL NOT NULL, rate REAL NOT NULL, UNIQUE(branch_id,resource_id,day));
CREATE TABLE IF NOT EXISTS task(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL REFERENCES branch, work_id INTEGER NOT NULL REFERENCES catalog, day TEXT NOT NULL, person TEXT NOT NULL, note TEXT NOT NULL DEFAULT '', done INTEGER NOT NULL DEFAULT 0, finished TEXT);
CREATE TABLE IF NOT EXISTS session(token TEXT PRIMARY KEY, role TEXT NOT NULL, expires INTEGER NOT NULL);
"""
def connect(path):
    db = sqlite3.connect(path, timeout=15)
    db.row_factory = sqlite3.Row
    db.execute("PRAGMA foreign_keys=ON")
    return db

def init(path):
    with closing(connect(path)) as db, db:
        db.execute("PRAGMA journal_mode=WAL")
        db.executescript(SCHEMA)
        db.execute("BEGIN IMMEDIATE")
        if db.execute("SELECT count(*) FROM catalog").fetchone()[0]:
            return
        for kind, names in {"type":["Городское","Районное","Сельское"], "work":["Уборка помещений","Техническое обслуживание","Поверка счётчика","Ремонт оборудования"], "equipment":["Счётчик электроэнергии","Тепловой узел","Водомер"], "param":["Дата обследования"]}.items():
            for name in names:
                db.execute("INSERT INTO catalog(kind,name,dtype) VALUES(?,?,?)",(kind,name,"date" if kind=="param" else "text"))
        resources = [("Электроэнергия","кВт·ч",7.25),("Тепло","Гкал",2380),("Вода","м³",52),("Газ","м³",8.4)]
        rids = [db.execute("INSERT INTO catalog(kind,name,unit,rate) VALUES('resource',?,?,?)",r).lastrowid for r in resources]
        cities = [("101000","Москва","Москва","ул. Мясницкая, 26"),("190000","Санкт-Петербург","Санкт-Петербург","Почтамтская ул., 9"),("420111","Казань","Татарстан","ул. Кремлёвская, 8"),("119019","Москва","Москва","ул. Арбат, 12"),("141400","Химки","Московская область","ул. Московская, 14"),("188300","Гатчина","Ленинградская область","пр. 25 Октября, 18"),("140000","Люберцы","Московская область","ул. Кирова, 16"),("197101","Санкт-Петербург","Санкт-Петербург","Каменноостровский пр., 22"),("422540","Зеленодольск","Татарстан","ул. Ленина, 7"),("143000","Одинцово","Московская область","ул. Молодёжная, 5"),("187000","Тосно","Ленинградская область","Советская ул., 11"),("422520","Васильево","Татарстан","ул. Свободы, 3")]
        people=["Мария Орлова","Олег Белов","Анна Захарова","Виктор Смирнов"]
        today=dt.date.today()
        for i,(code,city,region,address) in enumerate(cities):
            area=180+(i*47)%310
            bid=db.execute("INSERT INTO branch(code,city,region,address,area,floors,hours,person,visitors,type_id,photo,equipment) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",(code,city,region,address,area,1+i%2,"Пн-сб, 09:00-20:00",people[i%4],area*11,1 if i<8 else (3 if i==11 else 2),"/branch.jpg" if i==0 else "", "[8,9,10]")).lastrowid
            for j,rid in enumerate(rids):
                value=10000+i*120+j*13
                for m in range(2,11):
                    if m>2:
                        seasonal=[1,1.03,.96,1.01,.94,.91,.97,1.0][m-3]
                        use=area*[8.2,.027,.14,.81][j]*seasonal*(.94+((i*3+j*2+m)%7)/100)
                        if m==10 and (i,j) in [(0,0),(2,2),(4,1),(8,0)]:
                            use*=1.57
                        value+=round(use,3)
                    day=f"2026-{m:02}-{calendar.monthrange(2026,m)[1]}"
                    db.execute("INSERT INTO reading(branch_id,resource_id,day,value,rate) VALUES(?,?,?,?,?)",(bid,rid,day,round(value,3),resources[j][2]))
            db.execute("INSERT INTO task(branch_id,work_id,day,person,note,done) VALUES(?,?,?,?,?,?)",(bid,4+i%4,str(today+dt.timedelta(days=i-2)),people[i%4],"Плановые работы по графику",int(i==6)))

def catalog(db):
    return [dict(r) for r in db.execute("SELECT * FROM catalog ORDER BY id")]

def branches(db, role):
    where={"staff":" WHERE id=1","region":" WHERE region='Московская область'"}.get(role,"")
    result=[dict(r) for r in db.execute("SELECT * FROM branch"+where+" ORDER BY id")]
    for b in result:
        for key in ["equipment","params"]:
            b[key]=json.loads(b[key])
    return result

def permitted(db,role,bid):
    if bid not in {b["id"] for b in branches(db,role)}:
        raise PermissionError("Отделение вне вашей зоны доступа")

def previous(month):
    return str(dt.date.fromisoformat(month+"-01")-dt.timedelta(days=1))[:7]

def money(value):
    return float(Decimal(str(value)).quantize(Decimal(".01"),rounding=ROUND_HALF_UP))

def calculate(rows):
    last={}
    last_day={}
    buckets=defaultdict(dict)
    for row in rows:
        k=row["branch_id"],row["resource_id"]
        month=row["day"][:7]
        row["usage"]=row["cost"]=None
        if k in last:
            use=Decimal(str(row["value"]))-Decimal(str(last[k]))
            row["usage"]=float(use)
            row["cost"]=money(use*Decimal(str(row["rate"])))
            entry=buckets[month].setdefault(k,{"volume":0,"cost":0,"start":last_day[k],"end":row["day"]})
            entry["end"]=row["day"]
            entry["volume"]+=float(use)
            entry["cost"]+=row["cost"]
        last[k]=row["value"]
        last_day[k]=row["day"]
    return buckets

def complete_month(month, entry):
    first=dt.date.fromisoformat(month+"-01")
    end=calendar.monthrange(first.year,first.month)[1]
    return entry["start"]==str(first-dt.timedelta(days=1)) and entry["end"]==str(first.replace(day=end))

def state(db,role):
    bs=branches(db,role)
    ids=[b["id"] for b in bs]
    marks=",".join("?" for _ in ids)
    readings=[dict(r) for r in db.execute(f"SELECT * FROM reading WHERE branch_id IN ({marks}) ORDER BY day,id",ids)]
    tasks=[dict(r) for r in db.execute(f"SELECT * FROM task WHERE branch_id IN ({marks}) ORDER BY day,id",ids)]
    buckets=calculate(readings)
    return {"role":role,"roles":{k:{"label":v[0],"name":v[1],"access":sorted(v[2])} for k,v in ROLES.items()},"branches":bs,"catalog":catalog(db),"readings":list(reversed(readings)),"tasks":tasks,"months":sorted({r["day"][:7] for r in readings},reverse=True),"monthly":{m:[dict(branch_id=k[0],resource_id=k[1],volume=round(v["volume"],6),cost=money(v["cost"]),complete=complete_month(m,v)) for k,v in entries.items()] for m,entries in buckets.items()},"today":dt.date.today().isoformat()}

def string(data,key,maxlen=160):
    value=str(data.get(key,"")).strip()
    if not value or len(value)>maxlen:
        raise ValueError("Проверьте поле «"+key+"»")
    return value

def number(data,key,minimum=0,integer=False):
    try:
        value=float(data[key])
    except (TypeError,KeyError,ValueError):
        raise ValueError("Требуется число в поле "+key) from None
    if not math.isfinite(value) or not minimum<=value<=1e12 or (integer and value%1):
        raise ValueError("Недопустимое значение поля "+key)
    return int(value) if integer else value

def day(data,key="day"):
    return dt.date.fromisoformat(string(data,key,10)).isoformat()

def entry(db,kind,cid):
    row=db.execute("SELECT * FROM catalog WHERE id=? AND kind=?",(cid,kind)).fetchone()
    if row is None:
        raise ValueError("Запись справочника не найдена")
    return row

def add_reading(db,data,role):
    bid=number(data,"branch_id",1,True)
    permitted(db,role,bid)
    rid=number(data,"resource_id",1,True)
    resource=entry(db,"resource",rid)
    date=day(data)
    if date>dt.date.today().isoformat():
        raise ValueError("Показание нельзя внести будущей датой")
    val=number(data,"value")
    for operator,order in [("<","DESC"),(">","ASC")]:
        row=db.execute(f"SELECT value FROM reading WHERE branch_id=? AND resource_id=? AND day {operator} ? ORDER BY day {order} LIMIT 1",(bid,rid,date)).fetchone()
        if row and ((operator=="<" and val<row[0]) or (operator==">" and val>row[0])):
            raise ValueError("Показание нарушает хронологию счётчика")
    db.execute("INSERT INTO reading(branch_id,resource_id,day,value,rate) VALUES(?,?,?,?,?)",(bid,rid,date,val,resource["rate"]))

def save(db,kind,d,role):
    action={"branches":"branch","readings":"reading","tasks":"task","complete":"complete","catalog":"catalog"}.get(kind)
    rights=ROLES[role][2]
    if action not in rights and not (action=="complete" and "task" in rights):
        raise PermissionError("Действие недоступно для этой роли")
    if kind=="readings":
        rows=d.get("rows",[d])
        if not isinstance(rows,list) or not 1<=len(rows)<=3000:
            raise ValueError("Допустимо от 1 до 3000 строк")
        for i,row in enumerate(rows,1):
            try:
                add_reading(db,row,role)
            except (ValueError,sqlite3.IntegrityError) as e:
                raise ValueError(f"Строка {i}. "+("Показание на эту дату уже существует" if isinstance(e,sqlite3.IntegrityError) else str(e))) from e
    elif kind=="tasks":
        bid=number(d,"branch_id",1,True)
        permitted(db,role,bid)
        wid=entry(db,"work",number(d,"work_id",1,True))["id"]
        db.execute("INSERT INTO task(branch_id,work_id,day,person,note) VALUES(?,?,?,?,?)",(bid,wid,day(d),string(d,"person"),str(d.get("note",""))[:1000]))
    elif kind=="complete":
        row=db.execute("SELECT branch_id FROM task WHERE id=?",(number(d,"id",1,True),)).fetchone()
        if not row:
            raise ValueError("Работа не найдена")
        permitted(db,role,row[0])
        db.execute("UPDATE task SET done=1,finished=COALESCE(finished,?) WHERE id=?",(str(dt.date.today()),d["id"]))
    elif kind=="catalog":
        cat=string(d,"kind")
        if cat not in {"type","resource","work","equipment","param"}:
            raise ValueError("Неверный раздел")
        dtype=d.get("dtype","text")
        if dtype not in {"text","number","date","bool"}:
            raise ValueError("Неверный тип поля")
        fields=(string(d,"name"),string(d,"unit",20) if cat=="resource" else "",number(d,"rate") if cat=="resource" else 0,dtype)
        if d.get("id"):
            old=entry(db,cat,number(d,"id",1,True))
            if old["unit"]!=fields[1] or old["dtype"]!=dtype:
                raise ValueError("У существующей записи сохраните тип данных и единицу измерения")
            db.execute("UPDATE catalog SET name=?,rate=? WHERE id=?",(fields[0],fields[2],old["id"]))
        else:
            db.execute("INSERT INTO catalog(name,unit,rate,dtype,kind) VALUES(?,?,?,?,?)",(*fields,cat))
    elif kind=="branches":
        code=string(d,"code",6)
        if len(code)!=6 or not code.isascii() or not code.isdigit():
            raise ValueError("Введите шестизначный почтовый индекс")
        region=string(d,"region")
        if role=="region" and region!="Московская область":
            raise PermissionError("Доступ ограничен Московской областью")
        tid=entry(db,"type",number(d,"type_id",1,True))["id"]
        photo=str(d.get("photo",""))
        if photo and photo!="/branch.jpg" and not photo.startswith(("data:image/jpeg;base64,","data:image/png;base64,","data:image/webp;base64,")):
            raise ValueError("Выберите фото JPEG, PNG или WebP")
        if len(photo)>1800000:
            raise ValueError("Фото слишком большое")
        equipment=[entry(db,"equipment",int(x))["id"] for x in d.get("equipment",[])]
        params={}
        for k,v in d.get("params",{}).items():
            if v=="":
                continue
            typ=entry(db,"param",int(k))["dtype"]
            if typ=="number":
                v=number({"v":v},"v",-1e12)
            elif typ=="date":
                v=day({"day":v})
            elif typ=="bool" and v not in ["Да","Нет"]:
                raise ValueError("Выберите Да или Нет")
            params[k]=str(v)[:240]
        fields=(code,string(d,"city"),region,string(d,"address"),number(d,"area",.01),number(d,"floors",1,True),string(d,"hours"),string(d,"person"),number(d,"visitors",0,True),tid,photo,json.dumps(equipment),json.dumps(params))
        keys="code city region address area floors hours person visitors type_id photo equipment params".split()
        if d.get("id"):
            bid=number(d,"id",1,True)
            permitted(db,role,bid)
            db.execute("UPDATE branch SET "+",".join(k+"=?" for k in keys)+" WHERE id=?",(*fields,bid))
        else:
            db.execute("INSERT INTO branch("+",".join(keys)+") VALUES("+",".join("?" for _ in keys)+")",fields)
