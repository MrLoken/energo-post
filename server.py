"""Self-contained demo HTTP API and frontend. Python 3.9+."""
import argparse
import csv
import io
import json
import mimetypes
import os
import secrets
import sqlite3
import time
from contextlib import closing
from http import HTTPStatus
from http.cookies import SimpleCookie
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit
import model

BASE=Path(__file__).resolve().parent
MIME={"index.html":"text/html; charset=utf-8","app.js":"application/javascript; charset=utf-8","style.css":"text/css; charset=utf-8","branch.jpg":"image/jpeg","logo.svg":"image/svg+xml"}
class Handler(BaseHTTPRequestHandler):
    def reply(self, status, body, mime="application/json; charset=utf-8", headers=None):
        if isinstance(body,(dict,list)):
            body=json.dumps(body,ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header("Content-Type",mime)
        self.send_header("Content-Length",str(len(body)))
        self.send_header("X-Content-Type-Options","nosniff")
        self.send_header("Cache-Control","no-store")
        for k,v in (headers or {}).items():
            self.send_header(k,v)
        self.end_headers()
        self.wfile.write(body)
    def role(self,db):
        cookie=SimpleCookie(self.headers.get("Cookie",""))
        token=cookie["energy_session"].value if "energy_session" in cookie else ""
        row=db.execute("SELECT role FROM session WHERE token=? AND expires>?",(token,time.time())).fetchone()
        return row[0] if row else None
    def do_GET(self):
        path=urlsplit(self.path).path
        if path=="/health":
            return self.reply(200,{"status":"ok"})
        if path=="/api/openapi.json":
            return self.reply(200,(BASE/"openapi.json").read_bytes())
        if path.startswith("/api/"):
            with closing(model.connect(self.server.db_path)) as db:
                db.execute("BEGIN")
                role=self.role(db)
                if not role:
                    return self.reply(401,{"error":"Откройте демосессию"})
                state=model.state(db,role)
                key=path[5:]
                if key=="state":
                    return self.reply(200,state)
                if key in {"branches","readings","tasks","catalog","monthly"}:
                    return self.reply(200,state[key])
                if key=="export.csv":
                    rows=state["readings"]
                    out=io.StringIO()
                    writer=csv.writer(out,delimiter=";")
                    writer.writerow(["branch_id","resource_id","day","value","usage","rate","cost"])
                    for r in rows:
                        writer.writerow([r[k] for k in ["branch_id","resource_id","day","value","usage","rate","cost"]])
                    return self.reply(200,out.getvalue().encode("utf-8-sig"),"text/csv; charset=utf-8",{"Content-Disposition":"attachment; filename=readings.csv"})
            return self.reply(404,{"error":"Маршрут не найден"})
        # Serve the compiled React application when available, including hashed
        # Vite assets. Resolve paths before reading to keep requests inside dist.
        frontend=(BASE/"frontend"/"dist").resolve()
        if (frontend/"index.html").is_file():
            target=(frontend/("index.html" if path=="/" else path.lstrip("/"))).resolve()
            if target.is_relative_to(frontend) and target.is_file():
                mime=mimetypes.guess_type(target.name)[0] or "application/octet-stream"
                if mime.startswith("text/") or mime in {"application/javascript","image/svg+xml"}:
                    mime+="; charset=utf-8"
                return self.reply(200,target.read_bytes(),mime)
        name="index.html" if path=="/" else path[1:]
        if name in MIME and (BASE/"web"/name).is_file():
            return self.reply(200,(BASE/"web"/name).read_bytes(),MIME[name])
        return self.reply(404,{"error":"Страница не найдена"})
    def do_POST(self):
        path=urlsplit(self.path).path
        try:
            origin=self.headers.get("Origin")
            if origin and urlsplit(origin).netloc!=self.headers.get("Host"):
                raise PermissionError("Запрос с другого сайта")
            if self.headers.get_content_type()!="application/json":
                return self.reply(415,{"error":"Требуется application/json"})
            length=int(self.headers.get("Content-Length","0"))
            if not 0<length<=3_000_000:
                return self.reply(413,{"error":"Слишком большой или пустой запрос"})
            data=json.loads(self.rfile.read(length))
            if not isinstance(data,dict):
                raise ValueError("Требуется JSON-объект")
            with closing(model.connect(self.server.db_path)) as db,db:
                db.execute("BEGIN IMMEDIATE")
                if path=="/api/session":
                    role=data.get("role","admin")
                    if role not in model.ROLES:
                        raise ValueError("Выберите роль")
                    token=secrets.token_urlsafe(32)
                    db.execute("DELETE FROM session WHERE expires<=?",(time.time(),))
                    db.execute("INSERT INTO session VALUES(?,?,?)",(token,role,int(time.time())+86400))
                    db.commit()
                    return self.reply(200,{"role":role},headers={"Set-Cookie":f"energy_session={token}; Path=/; HttpOnly; SameSite=Strict; Max-Age=86400"})
                role=self.role(db)
                if not role:
                    return self.reply(401,{"error":"Откройте демосессию"})
                if path not in {"/api/branches","/api/readings","/api/tasks","/api/complete","/api/catalog"}:
                    return self.reply(404,{"error":"Маршрут не найден"})
                model.save(db,path[5:],data,role)
            return self.reply(200,{"ok":True})
        except PermissionError as e:
            self.reply(403,{"error":str(e)})
        except sqlite3.IntegrityError:
            self.reply(409,{"error":"Запись с таким индексом или названием уже существует"})
        except (ValueError,TypeError,KeyError,AttributeError) as e:
            self.reply(400,{"error":str(e)})
        except sqlite3.OperationalError:
            self.reply(503,{"error":"База временно недоступна. Повторите запрос."})

if __name__=="__main__":
    parser=argparse.ArgumentParser(description="Энергоконтроль")
    parser.add_argument("--host",default=os.getenv("HOST","127.0.0.1"))
    parser.add_argument("--port",type=int,default=int(os.getenv("PORT","8765")))
    parser.add_argument("--db",type=Path,default=BASE/"data"/"energy.sqlite3")
    args=parser.parse_args()
    args.db.parent.mkdir(parents=True,exist_ok=True)
    model.init(args.db)
    server=ThreadingHTTPServer((args.host,args.port),Handler)
    server.db_path=args.db
    print(f"Энергоконтроль — http://{args.host}:{args.port}",flush=True)
    server.serve_forever()
