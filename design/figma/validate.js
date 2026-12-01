const audit=[];const fontIssues=[];const overflow=[];const images=[];
for(const [key,record] of Object.entries(S)){
 const root=await figma.getNodeByIdAsync(record.id);const counts={};
 for(const n of root.query('*')){
  counts[n.type]=(counts[n.type]||0)+1;
  if(n.type==='TEXT'){
   if(n.fontName===figma.mixed||n.fontName.family!=='Manrope')fontIssues.push({id:n.id,name:n.name,font:n.fontName});
   const p=n.parent;if(p&&'width'in p&&n.width>p.width+2)overflow.push({screen:key,id:n.id,name:n.name,width:n.width,parentWidth:p.width});
  }
  if('fills'in n&&Array.isArray(n.fills))for(const paint of n.fills)if(paint.type==='IMAGE')images.push({id:n.id,name:n.name,type:n.type,width:n.width,height:n.height});
 }
 const content=root.query('FRAME[name="Содержимое"], FRAME[name="Мобильное содержимое"]').first();
 const visibleBottom=content?content.absoluteBoundingBox.y+content.height-root.absoluteBoundingBox.y:0;
 audit.push({screen:key,id:root.id,descendants:Object.values(counts).reduce((a,b)=>a+b,0),counts,contentBottom:visibleBottom,frameHeight:root.height,clipped:visibleBottom>root.height});
}
return {audit,fontIssues,overflow,images};
