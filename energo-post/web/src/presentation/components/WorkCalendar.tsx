import {useState} from 'react';
import type {EnergyState,Work} from '../../domain/Energy';
export function WorkCalendar({state,scope,onOpen}:{state:EnergyState;scope:string;onOpen:(task:Work)=>void}){
 const [month,setMonth]=useState(state.today.slice(0,7));
 const year=Number(month.slice(0,4)),index=Number(month.slice(5,7));
 const days=new Date(year,index,0).getDate(),offset=(new Date(year,index-1,1).getDay()+6)%7;
 const tasks=state.tasks.filter(t=>(!scope||t.branch_id===scope)&&!t.done);
 const upcoming=tasks.filter(t=>t.day<=new Date(Date.parse(state.today+'T12:00:00Z')+7*86400000).toISOString().slice(0,10)).sort((a,b)=>a.day.localeCompare(b.day));
 return <section className="panel calendar-panel"><div className="panel-heading"><div><h2>Календарь и напоминания</h2><p>Незавершённые работы на ближайшие 7 дней и просроченные</p></div><label>Месяц <input aria-label="Месяц календаря" type="month" value={month} onChange={e=>e.target.value&&setMonth(e.target.value)}/></label></div><div className="reminders" role="status">{upcoming.length?upcoming.slice(0,8).map(t=><button className="button" key={t.id} onClick={()=>onOpen(t)}>{t.day<state.today?'Просрочено':'Срок'} {t.day} · {state.branches.find(b=>b.id===t.branch_id)?.code} · {t.title}</button>):<p>Ближайших и просроченных работ нет.</p>}</div><div className="work-calendar">{['Пн','Вт','Ср','Чт','Пт','Сб','Вс'].map(d=><b className="calendar-weekday" key={d}>{d}</b>)}{Array.from({length:offset},(_,i)=><div key={'blank'+i}/>)}{Array.from({length:days},(_,i)=>{const day=month+'-'+String(i+1).padStart(2,'0');return <div className={'calendar-day '+(day===state.today?'today':'')} key={day}><b>{i+1}</b>{state.tasks.filter(t=>(!scope||t.branch_id===scope)&&t.day===day).map(t=><button className={'calendar-work '+(t.done?'done':t.day<state.today?'overdue':'')} key={t.id} onClick={()=>onOpen(t)}>{state.branches.find(b=>b.id===t.branch_id)?.code} · {t.title}</button>)}</div>;})}</div></section>;
}
