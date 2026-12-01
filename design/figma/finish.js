await $fig.done();
// Re-resolve paint caches after library overrides; keep every theme binding intact.
const variables=new Map();for(const id of Object.values(M.theme))variables.set(id,await figma.variables.getVariableByIdAsync(id));
const resolved=(id,node)=>{const v=variables.get(id);return figma.variables.setBoundVariableForPaint(figma.util.solidPaint(v.resolveForConsumer(node).value),'color',v)};
for(const n of figma.currentPage.query('*')){
 for(const key of ['fills','strokes']){
  if(!(key in n)||!Array.isArray(n[key]))continue;
  const paints=n[key];if(!paints.some(p=>p.type==='SOLID'&&variables.has(p.boundVariables?.color?.id)))continue;
  $fig.get(n.id).set({[key]:paints.map(p=>p.type==='SOLID'&&variables.has(p.boundVariables?.color?.id)?{...resolved(p.boundVariables.color.id,n),opacity:p.opacity??1}:p)});
 }
 if(n.type==='INSTANCE'&&n.name.startsWith('Кнопка / ')){
  const label=n.query('TEXT').first();const primary=label&&Array.isArray(label.fills)&&label.fills.some(p=>p.boundVariables?.color?.id===M.theme.white);
  $fig.get(n.id).set({fills:[resolved(primary?M.theme.green:M.theme.white,n)],strokes:primary?[]:[resolved(M.theme.line,n)],strokeWeight:1,cornerRadius:8});
 }
}
await $fig.done();

$fig.query('INSTANCE[name="Status / Badge"]').set({layoutSizingVertical:'HUG'});
for(const n of figma.currentPage.query('INSTANCE')){
 if(!n.name.startsWith('Кнопка / '))continue;
 for(const label of n.query('TEXT'))$fig.get(label.id).set({fontName:{family:'Manrope',style:'SemiBold'},fontSize:13});
}
await $fig.done();
