// Offline native Figma importer. No network calls, external service keys or flattened screenshots.
(async()=>{
 const pageName='Почта · Энергоучёт · Светлая и тёмная';
 const existing=figma.root.children.find(p=>p.name===pageName);
 if(existing){await figma.setCurrentPageAsync(existing);figma.viewport.scrollAndZoomIntoView(existing.children.filter(n=>n.type==='FRAME').slice(0,2));figma.closePlugin('Макет уже импортирован. Открыта готовая страница.');return;}
 const styles={400:'Regular',500:'Medium',600:'Semi Bold',700:'Bold'};
 await Promise.all(Object.values(styles).map(style=>figma.loadFontAsync({family:'Inter',style})));
 const page=figma.createPage();page.name=pageName;await figma.setCurrentPageAsync(page);
 const variables={},components=new Map(),icons=new Map(),frames={},hotspots=[];let componentIndex=0, iconIndex=0, componentY=0;
 const rgb=hex=>({r:parseInt(hex.slice(1,3),16)/255,g:parseInt(hex.slice(3,5),16)/255,b:parseInt(hex.slice(5,7),16)/255});
 for(const [theme,palette]of Object.entries(DESIGN.palettes)){
  const collection=figma.variables.createVariableCollection('Почта / '+(theme==='light'?'Светлая':'Тёмная')+' / Цвета');
  variables[theme]={};for(const [role,hex]of Object.entries(palette)){const v=figma.variables.createVariable(role,collection,'COLOR');v.scopes=['FRAME_FILL','SHAPE_FILL','TEXT_FILL','STROKE_COLOR'];v.setValueForMode(collection.modes[0].modeId,rgb(hex));variables[theme][role]=v;}
 }
 const paint=(theme,role)=>{if(!role)return[];const p={type:'SOLID',color:rgb(DESIGN.palettes[theme][role]||role)};return[variables[theme][role]?figma.variables.setBoundVariableForPaint(p,'color',variables[theme][role]):p]};
 function frame(parent,name,x,y,w,h,type='FRAME'){const n=type==='COMPONENT'?figma.createComponent():figma.createFrame();n.name=name;n.resize(w,h);n.fills=[];n.clipsContent=false;if(parent)parent.appendChild(n);n.x=x;n.y=y;return n;}
 function recolorVectors(node,theme,fillRole,strokeRole){const stack=[node];while(stack.length){const n=stack.pop();if('fills'in n&&Array.isArray(n.fills)&&n.fills.length&&fillRole)n.fills=paint(theme,fillRole);if('strokes'in n&&Array.isArray(n.strokes)&&n.strokes.length&&strokeRole)n.strokes=paint(theme,strokeRole);if('children'in n)stack.push(...n.children);}}
 function iconNode(spec,parent,theme){const key=theme+'/'+spec.name+'/'+spec.size+'/'+spec.color;let master=icons.get(key);if(!master){const col=DESIGN.palettes[theme][spec.color];const svg='<svg xmlns="http://www.w3.org/2000/svg" width="'+spec.size+'" height="'+spec.size+'" viewBox="0 0 24 24" fill="none" stroke="'+col+'" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round">'+DESIGN.icons[spec.name]+'</svg>';const imported=figma.createNodeFromSvg(svg);master=figma.createComponentFromNode(imported);master.name='Icon/'+spec.name+'/'+theme;page.appendChild(master);master.x=-590+(iconIndex%5)*55;master.y=80+Math.floor(iconIndex/5)*85;iconIndex++;recolorVectors(master,theme,null,spec.color);icons.set(key,master);}const n=master.createInstance();parent.appendChild(n);n.x=spec.x;n.y=spec.y;return n;}
 function propsOf(spec){const result={};for(const n of spec.items||[])if(n.k==='text'&&n.prop)result[n.prop]=n.text;return result;}
 function make(spec,parent,theme,definition=false,propOwner=null,propKeys=null){let n;
  if(spec.k==='group'){
   if(spec.component&&!definition){const key=theme+'/'+spec.component;let record=components.get(key);if(!record){const master=frame(page,spec.component+' / '+theme,-1900,componentY,spec.w,spec.h,'COMPONENT');componentY+=spec.h+42;componentIndex++;const keys={};for(const child of spec.items)make(child,master,theme,false,master,keys);record={master,keys};components.set(key,record);}n=record.master.createInstance();parent.appendChild(n);const values=propsOf(spec),overrides={};for(const [key,value]of Object.entries(values))if(record.keys[key])overrides[record.keys[key]]=value;n.setProperties(overrides);}
   else{n=frame(parent,spec.name,spec.x,spec.y,spec.w,spec.h);for(const child of spec.items)make(child,n,theme,false,propOwner,propKeys);}
   n.name=spec.name;n.x=spec.x;n.y=spec.y;return n;
  }
  if(spec.k==='icon')return iconNode(spec,parent,theme);
  if(spec.k==='rect'){n=figma.createRectangle();n.name=spec.name||'Поверхность / '+spec.fill;n.resize(spec.w,spec.h);n.fills=paint(theme,spec.fill);n.strokes=paint(theme,spec.stroke);n.strokeWeight=spec.sw||1;n.cornerRadius=spec.r||0;parent.appendChild(n);n.x=spec.x;n.y=spec.y;}
  else if(spec.k==='text'){n=figma.createText();n.fontName={family:'Inter',style:styles[spec.weight]};n.fontSize=spec.size;n.lineHeight={unit:'PERCENT',value:100};n.characters=spec.text;n.name=spec.prop||spec.text;n.fills=paint(theme,spec.color);parent.appendChild(n);n.x=spec.x;n.y=spec.y;if(spec.prop&&propOwner){let key=propKeys[spec.prop];if(!key){key=propOwner.addComponentProperty(spec.prop,'TEXT',spec.text);propKeys[spec.prop]=key;}n.componentPropertyReferences={characters:key};}}
  else if(spec.k==='path'){const f=DESIGN.palettes[theme][spec.fill]||spec.fill||'none',s=DESIGN.palettes[theme][spec.stroke]||spec.stroke||'none';n=figma.createNodeFromSvg('<svg xmlns="http://www.w3.org/2000/svg" width="'+parent.width+'" height="'+parent.height+'" viewBox="0 0 '+parent.width+' '+parent.height+'"><path d="'+spec.d+'" fill="'+f+'" stroke="'+s+'" stroke-width="'+spec.sw+'"/></svg>');n.name='Вектор / Диаграмма';parent.appendChild(n);n.x=0;n.y=0;recolorVectors(n,theme,spec.fill,spec.stroke);}
  return n;
 }
 for(const [theme,palette]of Object.entries(DESIGN.palettes)){
  for(let i=0;i<DESIGN.scenes.length;i++){
   const spec=DESIGN.scenes[i],mobile=spec.w<600,pair=i*2+(theme==='dark'?1:0);
   const x=(pair%4)*1600,y=Math.floor(pair/4)*1240;
   const root=frame(page,(theme==='light'?'Светлая / ':'Тёмная / ')+spec.name,x,y,spec.w,spec.h);root.clipsContent=true;
   for(const node of spec.items)make(node,root,theme);
   frames[spec.key+'-'+theme]=root;
   const interactionLayer=frame(root,'Переходы · скрыть для редактирования',0,0,spec.w,spec.h);
   for(const h of DESIGN.hotspots[spec.key]){const target=h.target==='@theme'?spec.key+'-'+(theme==='light'?'dark':'light'):h.target+'-'+theme;if(target===spec.key+'-'+theme)continue;const n=frame(interactionLayer,'Переход / '+h.label,h.x,h.y,h.w,h.h);n.fills=[{type:'SOLID',color:{r:0,g:0,b:0},opacity:.001}];hotspots.push({node:n,target});}
  }
 }
 for(const h of hotspots){const destination=frames[h.target];if(!destination)throw Error('Не найден экран '+h.target);await h.node.setReactionsAsync([{trigger:{type:'ON_CLICK'},actions:[{type:'NODE',destinationId:destination.id,navigation:'NAVIGATE',transition:{type:'DISSOLVE',duration:.16,easing:{type:'EASE_OUT'}},resetScrollPosition:true}]}]);}
 const cover=frame(page,'Начните здесь · две темы',0,-390,6240,260);cover.fills=paint('light','surface');
 const coverItems=[{k:'text',x:36,y:38,text:'ПОЧТА РОССИИ / ЭНЕРГОУЧЁТ',size:13,weight:700,color:'brand'},{k:'text',x:36,y:78,text:'Один сервис. Две рабочие темы.',size:40,weight:600,color:'ink'},{k:'text',x:36,y:147,text:DESIGN.scenes.length+' экранов × светлая и тёмная версии · компоненты · цветовые переменные · кликабельные переходы',size:17,weight:400,color:'muted'},{k:'text',x:36,y:195,text:'Начните с «Светлая / 01 · Мониторинг сети». Для просмотра нажмите Present. Тема переключается в нижней части меню.',size:14,weight:400,color:'muted'}];coverItems.forEach(s=>make(s,cover,'light'));
 page.flowStartingPoints=[{nodeId:frames['overview-light'].id,name:'Почта · Светлая тема'},{nodeId:frames['overview-dark'].id,name:'Почта · Тёмная тема'},{nodeId:frames['mobilehome-light'].id,name:'Мобильный ввод показания'}];page.backgrounds=[{type:'SOLID',color:rgb('#E6EAF0')}];
 page.selection=[frames['overview-light'],frames['overview-dark']];figma.viewport.scrollAndZoomIntoView(page.selection);
 figma.closePlugin('Созданы '+DESIGN.scenes.length*2+' редактируемых экранов, две темы и '+hotspots.length+' переходов.');
})().catch(error=>{figma.closePlugin('Импорт остановлен: '+error.message);});
