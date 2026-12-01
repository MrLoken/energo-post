export async function api(path, data) {
  const response = await fetch(`/api/${path}`, data === undefined ? {} : {
    method: 'POST', headers: {'Content-Type':'application/json'}, body: JSON.stringify(data),
  });
  const body = await response.json();
  if (!response.ok) throw Object.assign(new Error(body.error || 'Не удалось выполнить запрос'), {status:response.status});
  return body;
}
export async function loadState() {
  try { return await api('state'); }
  catch (error) {
    if (error.status !== 401) throw error;
    await api('session', {role:'admin'});
    return api('state');
  }
}
export const number = (value, digits=0) => Number(value || 0).toLocaleString('ru-RU', {maximumFractionDigits:digits});
export const rub = value => `${number(value)} ₽`;
export const sum = (rows, key) => rows.reduce((total,row)=>total + Number(row[key] || 0),0);
export const monthLabel = month => {
  const label = new Date(`${month}-01T12:00:00`).toLocaleDateString('ru-RU',{month:'long',year:'numeric'}).replace(' г.','');
  return label[0].toUpperCase()+label.slice(1);
};
export const previous = month => {
  const date = new Date(`${month}-01T12:00:00`); date.setMonth(date.getMonth()-1);
  return `${date.getFullYear()}-${String(date.getMonth()+1).padStart(2,'0')}`;
};
export function deviations(state, month, scope=0) {
  const before = state.monthly[previous(month)] || [];
  return (state.monthly[month] || []).filter(row=>!scope || row.branch_id===Number(scope)).flatMap(row=>{
    const base = before.find(old=>old.branch_id===row.branch_id && old.resource_id===row.resource_id);
    if (!row.complete || !base?.complete || base.volume<=0 || row.volume<=base.volume*1.2) return [];
    return [{...row,base:base.volume,change:(row.volume/base.volume-1)*100,effect:(row.volume-base.volume)*row.cost/row.volume}];
  }).sort((a,b)=>b.effect-a.effect);
}
