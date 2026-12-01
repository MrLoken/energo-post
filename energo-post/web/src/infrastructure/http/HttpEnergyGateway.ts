import type { components } from './schema';
import type { EnergyGateway } from '../../application/ports/EnergyGateway';
import type { Branch, CatalogEntry, CommandData, EnergyState, Monthly, Register, Work, ImportReading, ImportReport } from '../../domain/Energy';

type Schema=components['schemas'];
type BranchDto=Schema['Branch'];
type WorkDto=Schema['WorkOrder'];
type Session=Schema['Session'];
type Page<T>={items:T[];nextCursor:string|null};
interface Job { id:string;state:string;createdAt:string }
interface Metric { value:string|null;quality:{coverage:string;missingReasons:string[]} }
interface Analysis {kind:string;value:{rows:{branchId:string;resourceId:string;period:{from:string;to:string};consumption:Metric;cost:Metric;perVisitor:Metric;perSquareMeter?:Metric}[]}}
export class ApiError extends Error {constructor(message:string,public status:number,public code:string='requestFailed'){super(message);}}
const date=(value:string)=>new Intl.DateTimeFormat('sv-SE',{timeZone:'Europe/Moscow',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date(value));
const text=(d:CommandData,k:string)=>String(d[k]??'');
const kindNames:Record<string,string>={objectTypes:'type',workTypes:'work',equipmentTypes:'equipment'};
const statusNames:Record<string,string>={planned:'Запланировано',inProgress:'В работе',awaitingAcceptance:'На приёмке',accepted:'Принято',cancelled:'Отменено'};

export class HttpEnergyGateway implements EnergyGateway {
  private session:Session|null=null;
  private points:Schema['MeteringPoint'][]=[];
  private tariffs:Schema['Tariff'][]=[];
  private setupSteps=new Map<string,{point?:string;meter?:string;installation?:string;register:string}>();
  private entityType:Schema['EntityType']|null=null;
  private importKeys=new Map<string,string>();
  private refreshPromise:Promise<void>|null=null;
  private loading:Promise<EnergyState>|null=null;
  private branches:BranchDto[]=[];
  private works:WorkDto[]=[];
  private catalogs:Schema['Catalog'][]=[];
  private entries:Schema['CatalogEntry'][]=[];
  private registers:Register[]=[];
  private state:EnergyState|null=null;
  constructor(private readonly request:typeof fetch=(input,init)=>fetch(input,init)){}

  private async auth(path:string,body?:unknown):Promise<Response>{
    const headers:Record<string,string>={};
    if(body!==undefined)headers['Content-Type']='application/json';
    if(path!=='login')headers['X-CSRF-Token']=sessionStorage.getItem('energo-csrf')||'';
    return this.request('/api/v1/auth/'+path,{method:'POST',credentials:'same-origin',headers,body:body===undefined?undefined:JSON.stringify(body)});
  }
  private remember(session:Session){this.session=session;sessionStorage.setItem('energo-csrf',session.csrfToken);}
  private clear(){this.session=null;this.state=null;sessionStorage.removeItem('energo-csrf');}
  private async problem(response:Response):Promise<never>{
    const problem=await response.json().catch(()=>({})) as {code?:string;title?:string;traceId?:string};
    const messages:Record<string,string>={unauthenticated:'Введите почту и пароль.',sessionExpired:'Сессия истекла. Войдите снова.',permissionDenied:'Недостаточно прав для этого действия.',versionConflict:'Запись изменена. Обновите данные и повторите.',differentActorRequired:'Проверку должен выполнить другой сотрудник.',separationOfDuties:'Вы не можете принять собственную работу.',invalidReadingChain:'Значение нарушает цепочку показаний. Проверьте ввод или зарегистрируйте сброс.',rateLimitExceeded:'Слишком много попыток. Попробуйте позже.'};
    const titles:Record<string,string>={'The reading is too far in the future.':'Дата показания находится в будущем.','An accepted reading exists at that instant.':'На этот момент уже есть принятое показание.'};
    throw new ApiError(messages[problem.code||'']||titles[problem.title||'']||problem.title||'Не удалось выполнить запрос.',response.status,problem.code);
  }
  private async refresh():Promise<void>{
    if(this.refreshPromise)return this.refreshPromise;
    this.refreshPromise=(async()=>{
      if(!sessionStorage.getItem('energo-csrf'))throw new ApiError('Войдите в рабочее пространство.',401);
      const response=await this.auth('refresh');
      if(!response.ok){this.clear();return this.problem(response);}
      this.remember(await response.json() as Session);
    })().finally(()=>{this.refreshPromise=null;});
    return this.refreshPromise;
  }
  async login(email:string,password:string){const response=await this.auth('login',{email,password});if(!response.ok)return this.problem(response);this.remember(await response.json() as Session);}
  async logout(){try{const response=await this.auth('logout');if(!response.ok&&response.status!==401)await this.problem(response);}finally{this.clear();}}
  private async call<T>(path:string,method='GET',body?:unknown,version?:string,retry=true,key?:string):Promise<T>{
    if(!this.session)await this.refresh();
    const headers:Record<string,string>={Authorization:'Bearer '+this.session!.accessToken};
    if(method!=='GET')headers['Idempotency-Key']=key??crypto.randomUUID();
    if(body!==undefined)headers['Content-Type']='application/json';
    if(version)headers['If-Match']='"'+version+'"';
    const response=await this.request('/api/v1'+path,{method,headers,credentials:'same-origin',body:body===undefined?undefined:JSON.stringify(body)});
    if(response.status===401&&retry){await this.refresh();return this.call(path,method,body,version,false,headers['Idempotency-Key']);}
    if(!response.ok)return this.problem(response);
    return response.status===204?undefined as T:await response.json() as T;
  }
  private async all<T>(path:string):Promise<T[]>{
    const [pathname,query='']=path.split('?');const parameters=new URLSearchParams(query);parameters.set('limit','200');
    const result:T[]=[];let cursor:string|null=null;const seen=new Set<string>();
    do{if(cursor){if(seen.has(cursor))throw new Error('Сервер повторил курсор. Обновите страницу.');seen.add(cursor);parameters.set('cursor',cursor);}
      const page=await this.call<Page<T>>(pathname+'?'+parameters.toString());result.push(...page.items);cursor=page.nextCursor;
    }while(cursor);
    return result;
  }
  load():Promise<EnergyState>{
    if(this.loading)return this.loading;
    this.loading=this.loadCore().finally(()=>{this.loading=null;});return this.loading;
  }
  private async loadCore():Promise<EnergyState>{
    const me=await this.call<Schema['Me']>('/me');
    const grants=me.grants.map(g=>g.permission);
    const [branches,regions,resources,units,catalogs,installations,points,readings,works,tariffs,jobs,occupancies,users,entityTypes,equipment]=await Promise.all([
      this.all<BranchDto>('/branches'),this.all<Schema['Region']>('/regions'),this.all<Schema['Resource']>('/resources'),this.all<Schema['Unit']>('/units'),this.all<Schema['Catalog']>('/catalogs'),
      this.all<Schema['Installation']>('/installations'),this.all<Schema['MeteringPoint']>('/metering-points'),this.all<Schema['Reading']>('/readings'),this.all<WorkDto>('/work-orders'),
      this.all<Schema['Tariff']>('/tariffs'),this.all<Job>('/jobs?sort=-createdAt'),this.all<Schema['Occupancy']>('/occupancy'),
      grants.includes('access.read')?this.all<Schema['User']>('/users'):Promise.resolve([]),this.all<Schema['EntityType']>('/entity-types'),this.all<Schema['Equipment']>('/equipment')
    ]);
    this.branches=branches;this.points=points;this.tariffs=tariffs;this.works=works;this.catalogs=catalogs;this.entityType=entityTypes.find(t=>t.code==='branch')||null;
    const entries=await Promise.all(catalogs.filter(c=>kindNames[c.kind]||c.kind==='custom').map(async c=>(await this.all<Schema['CatalogEntry']>(`/catalogs/${c.id}/entries`)).map(item=>({...item,kind:kindNames[c.kind]||'custom:'+c.id}))));
    this.entries=entries.flat();
    const catalog:CatalogEntry[]=[...resources.map(r=>({id:r.id,version:r.version,kind:'resource',name:r.name,baseUnitId:r.baseUnitId,unit:units.find(u=>u.id===r.baseUnitId)?.code||'',rate:Number(tariffs.find(t=>t.resourceId===r.id)?.rate||0),dtype:'text'})),
      ...entries.flat().map(c=>({id:c.id,version:c.version,kind:c.kind,name:c.name,unit:'',rate:0,dtype:'text'}))];
    const publishedFields=this.entityType?.publishedVersionId?(await this.call<Schema['DefinitionVersion']>(`/entity-type-versions/${this.entityType.publishedVersionId}`)).fields:[];
    catalog.push(...publishedFields.map(f=>({id:f.id,version:'1',kind:'param',name:f.label,unit:'',rate:0,dtype:f.kind})));
    const name=(id:string)=>users.find(u=>u.id===id)?.displayName||(id===me.user.id?me.user.displayName:'Сотрудник');
    this.registers=installations.flatMap(i=>{
      const point=points.find(p=>p.id===i.meteringPointId);if(!point)return [];
      return i.registers.map(r=>({id:r.id,installationId:i.id,branchId:point.branchIds[0],resourceId:point.resourceId,label:`${branches.find(b=>b.id===point.branchIds[0])?.code||'Узел'} · ${resources.find(x=>x.id===point.resourceId)?.name||''} · ${r.name}`}));
    });
    const calendarMonths=[...new Set(readings.map(r=>date(r.measuredAt).slice(0,7)))].sort().reverse().slice(0,12);
    const results=await Promise.all(calendarMonths.map(async month=>{
      const [year,index]=month.split('-').map(Number),offset=3*60*60*1000;
      const value=await this.call<Analysis['value']>('/analytics/overview','POST',{branchIds:branches.map(b=>b.id),regionId:null,resourceIds:[],period:{from:new Date(Date.UTC(year,index-1,1)-offset).toISOString(),to:new Date(Date.UTC(year,index,1)-offset).toISOString()},granularity:'month',groupBy:'branch',comparisonPeriod:null,includeEstimated:true});
      return {kind:'calculation',value};
    }));
    const monthly:Record<string,Monthly[]>={};const seen=new Set<string>();
    for(const result of results)for(const row of result.value.rows){
      const start=date(row.period.from),end=date(row.period.to);const month=start.slice(0,7);
      // A partial or multi-month job is not a monthly total.
      const next=new Date(start+'T12:00:00Z');next.setUTCMonth(next.getUTCMonth()+1);
      if(!start.endsWith('-01')||end!==next.toISOString().slice(0,10))continue;
      const key=[month,row.branchId,row.resourceId].join('/');if(seen.has(key))continue;seen.add(key);
      (monthly[month]??=[]).push({branch_id:row.branchId,resource_id:row.resourceId,volume:Number(row.consumption.value||0),cost:Number(row.cost.value||0),complete:Number(row.consumption.quality.coverage)>=.999999&&Number(row.cost.quality.coverage)>=.999999&&row.cost.value!==null&&row.consumption.value!==null,perVisitor:row.perVisitor.value===null?null:Number(row.perVisitor.value),perArea:row.perSquareMeter?.value==null?null:Number(row.perSquareMeter.value)});
    }
    const mappedBranches:Branch[]=branches.map(b=>{
      const occupancy=occupancies.filter(o=>o.branchId===b.id).sort((a,b)=>b.period.to.localeCompare(a.period.to))[0];
      return {id:b.id,version:b.version,code:b.code,city:b.address.locality,region:regions.find(r=>r.id===b.regionId)?.name||b.address.region,regionId:b.regionId,address:[b.address.street,b.address.building].filter(Boolean).join(', '),area:Number(b.area),floors:b.floors,hours:b.openingHours.weekly[0]?`${b.openingHours.weekly[0].opensAt}-${b.openingHours.weekly[0].closesAt}`:'Не указан',person:b.responsibleUserIds.map(name).join(', ')||'Не назначен',visitors:Number(occupancy?.visitors||0),type_id:b.typeId,photo:(()=>{const f=publishedFields.find(f=>f.label==='Фотография (URL)');const value=f?b.fields[f.id]:null;return value?.kind==='text'&&/^https:\/\//.test(value.value)?value.value:b.code==='101000'?'/branch.jpg':'';})(),equipment:equipment.filter(e=>e.branchId===b.id).map(e=>e.name),params:Object.fromEntries(Object.entries(b.fields).map(([k,v])=>[k,v.kind==='null'?'':String('value' in v?v.value:'')]))};
    });
    const state:EnergyState={userId:me.user.id,role:'current',roles:{current:{name:me.user.displayName,label:'Учётная запись · PostgreSQL',access:[...(grants.includes('registry.write')?['branch']:[]),...(grants.includes('metering.write')?['reading']:[]),...(grants.includes('maintenance.write')?['task','complete']:[]),...(grants.includes('access.write')?['catalog','admin']:[]),...(grants.includes('calculation.write')?['calculate']:[])]}},branches:mappedBranches,catalog,
      readings:readings.map(r=>{const register=this.registers.find(x=>x.id===r.registerId);return {id:r.id,version:r.version,branch_id:register?.branchId||'',resource_id:register?.resourceId||'',day:date(r.measuredAt),value:r.value,usage:null,cost:null,state:r.state};}).filter(r=>!!r.branch_id).sort((a,b)=>b.day.localeCompare(a.day)),
      tasks:works.map(w=>({id:w.id,version:w.version,branch_id:w.branchId,work_id:w.workTypeId,day:date(w.dueAt),person:w.assigneeId?name(w.assigneeId):'Не назначен',note:w.description,done:['accepted','cancelled'].includes(w.status),status:w.status,title:w.title,checklist:w.checklist})),monthly,months:[...new Set([...Object.keys(monthly),...readings.map(r=>date(r.measuredAt).slice(0,7))])].sort().reverse(),today:date(new Date().toISOString()),registers:this.registers,users:users.filter(u=>u.kind==='human'&&u.active).map(u=>({id:u.id,name:u.displayName})),regions:regions.map(r=>({id:r.id,name:r.name})),catalogDefinitions:catalogs.filter(c=>c.kind==='custom').map(c=>({id:c.id,name:c.name,version:c.version})),units:units.map(u=>({id:u.id,code:u.code,dimension:u.dimension})),pendingJobs:jobs.filter(j=>['queued','running'].includes(j.state)).length};
    if(!state.users.some(u=>u.id===me.user.id))state.users.push({id:me.user.id,name:me.user.displayName});
    if(!state.months.length)state.months=[state.today.slice(0,7)];
    this.state=state;return state;
  }
  async execute(action:string,data:CommandData={}):Promise<EnergyState|ImportReport|void>{
    if(action==='state')return this.load();
    if(action==='session')throw new Error('Роли назначаются администратором. Для другой учётной записи выйдите из системы.');
    if(action==='addParameter'){
      const existing=this.entityType?.fields||[];
      if(existing.some(f=>f.label===text(data,'name'))){
        const versions=await this.all<Schema['DefinitionVersion']>('/entity-types/24ef3940-7356-5e57-a289-6461108d1d03/versions');
        const draft=versions.find(v=>v.state==='draft'&&v.fields.some(f=>f.label===text(data,'name')&&f.kind===text(data,'dtype')));
        if(draft){await this.call(`/entity-type-versions/${draft.id}/publish`,'POST',{reason:'Публикация дополнительного параметра'},draft.version);return;}
        throw new Error('Параметр с таким названием уже существует.');
      }
      const id=crypto.randomUUID();const field:Schema['FieldDefinition']={id,code:id.replaceAll('-',''),label:text(data,'name'),kind:text(data,'dtype') as 'text',required:false,nullable:true,editable:true,computed:false,filterable:true,unitId:null,min:null,max:null,maxLength:4000,defaultValue:null,targetEntityTypeId:null};
      if(this.entityType)await this.call(`/entity-types/${this.entityType.id}/versions`,'POST',{baseVersionId:this.entityType.publishedVersionId,name:'Параметры отделения',fields:[...existing,field],workflowDefinitionId:null},this.entityType.version);
      else await this.call('/entity-types','POST',{code:'branch',name:'Параметры отделения',scopeKind:'branch',fields:[field],workflowDefinitionId:null});
      const versions=await this.all<Schema['DefinitionVersion']>('/entity-types/24ef3940-7356-5e57-a289-6461108d1d03/versions');
      const draft=versions.find(v=>v.state==='draft'&&v.fields.some(f=>f.id===id));if(!draft)throw new Error('Черновик параметра не найден.');
      await this.call(`/entity-type-versions/${draft.id}/publish`,'POST',{reason:'Публикация дополнительного параметра'},draft.version);return;
    }
    if(action==='newCatalog'){await this.call('/catalogs','POST',{code:crypto.randomUUID(),name:text(data,'name'),kind:'custom'});return;}
    if(action==='importReadings'){
      const rows=data.rows as ImportReading[];
      if(!Array.isArray(rows)||!rows.length||rows.length>500)throw new Error('Допустимо от 1 до 500 показаний.');
      const report:ImportReport={accepted:0,errors:[]};
      for(const [index,row] of rows.entries()){
        try{
          const register=this.registers.find(r=>r.id===row.register_id);if(!register)throw new Error('Регистр недоступен.');
          const signature=JSON.stringify(row);const key=this.importKeys.get(signature)||crypto.randomUUID();this.importKeys.set(signature,key);
          await this.call('/readings','POST',{installationId:register.installationId,registerId:register.id,measuredAt:new Date(row.day+'T12:00:00+03:00').toISOString(),value:row.value,source:'import',sourceReference:'CSV',fileIds:[],externalIds:[]},undefined,true,key);
          report.accepted++;
        }catch(e){report.errors.push({row:index+2,message:e instanceof Error?e.message:'Сбой сохранения'});}
      }
      return report;
    }
    if(action==='readings'){
      if(data.rows)throw new Error('Пакетный импорт в этом API ещё не реализован. Введите показание отдельно.');
      const register=this.registers.find(r=>r.id===text(data,'register_id'));if(!register)throw new Error('Выберите установленный регистр.');
      await this.call('/readings','POST',{installationId:register.installationId,registerId:register.id,measuredAt:new Date(text(data,'day')+'T12:00:00+03:00').toISOString(),value:text(data,'value'),source:'manual',sourceReference:null,fileIds:[],externalIds:[]});return;
    }
    if(action==='tasks'){
      const title=this.state?.catalog.find(c=>c.id===text(data,'work_id'))?.name||'Работа';
      await this.call('/work-orders','POST',{branchId:text(data,'branch_id'),equipmentId:null,workTypeId:text(data,'work_id'),title,description:text(data,'note')||title,scheduledAt:new Date(text(data,'day')+'T00:00:00+03:00').toISOString(),dueAt:new Date(text(data,'day')+'T23:59:00+03:00').toISOString(),assigneeId:text(data,'person')||null,contractorId:null,checklist:[],plannedCost:null,fields:{}});return;
    }
    if(action==='complete'){
      const work=this.works.find(w=>w.id===text(data,'id'));if(!work)throw new Error('Обновите список работ.');
      const operation=work.status==='planned'?'start':work.status==='inProgress'?'submit':'accept';
      const reason=text(data,'reason')||'Подтверждено через рабочее пространство';
      const body=operation==='submit'?{answers:work.checklist.map(item=>({itemId:item.id,done:data['check_'+item.id]==='on',comment:null})),fileIds:[],actualCost:null,comment:reason}:{reason};
      await this.call(`/work-orders/${work.id}/${operation}`,'POST',body,work.version);return;
    }
    if(action==='branches'){
      if(data.photo_url!==undefined){
        const value=text(data,'photo_url');if(value){let url:URL;try{url=new URL(value);}catch{throw new Error('Укажите полный HTTPS-адрес фотографии.');}if(url.protocol!=='https:')throw new Error('Фотография должна быть доступна по HTTPS.');}
        let photo=this.state?.catalog.find(c=>c.kind==='param'&&c.name==='Фотография (URL)');
        if(!photo&&value){await this.execute('addParameter',{name:'Фотография (URL)',dtype:'text'});await this.load();photo=this.state?.catalog.find(c=>c.kind==='param'&&c.name==='Фотография (URL)');}
        if(photo)data['param_'+photo.id]=value;
      }
      const original=this.branches.find(b=>b.id===text(data,'id'));
      const region=this.state?.regions.find(r=>r.name===text(data,'region'));if(!region)throw new Error('Выберите существующий регион.');
      const address=text(data,'address').match(/^(.*?)[,\s]+(\d[^,]*)$/);if(!address)throw new Error('Укажите улицу и номер дома, например «ул. Ленина, 10».');
      const fields:Schema['FieldValues']={...original?.fields};
      for(const field of this.state?.catalog.filter(c=>c.kind==='param')||[]){
        const value=data['param_'+field.id];if(value===undefined)continue;
        if(value===''){delete fields[field.id];continue;}
        if(field.dtype==='boolean')fields[field.id]={kind:'boolean',value:value==='true'};
        else if(field.dtype==='number')fields[field.id]={kind:'number',value:String(value)};
        else if(field.dtype==='date')fields[field.id]={kind:'date',value:String(value)};
        else fields[field.id]={kind:'text',value:String(value)};
      }
      const payload={name:`ОПС ${text(data,'code')} · ${text(data,'city')}`,address:{postalCode:text(data,'code'),region:region.name,locality:text(data,'city'),street:address[1],building:address[2],latitude:null,longitude:null},typeId:text(data,'type_id'),floors:Number(data.floors),responsibleUserIds:text(data,'person')?[text(data,'person')]:[],photoFileIds:original?.photoFileIds||[],documentFileIds:original?.documentFileIds||[],fields};
      if(original){
        if(Number(original.area)!==Number(data.area)||original.regionId!==region.id)throw new Error('Площадь и регион изменяются через историю объекта; в этой форме доступны паспортные данные.');
        await this.call(`/branches/${original.id}`,'PUT',payload,original.version);
      }else await this.call('/branches','POST',{...payload,code:text(data,'code'),regionId:region.id,area:text(data,'area'),timezone:'Europe/Moscow',openingHours:{weekly:[1,2,3,4,5,6].map(weekday=>({weekday,opensAt:'09:00',closesAt:'20:00',endsNextDay:false})),exceptions:[]},operationFrom:new Date().toISOString().slice(0,10),operationTo:null,externalIds:[]});
      return;
    }
    if(action==='createUser'){await this.call('/users','POST',{email:text(data,'email'),displayName:text(data,'name'),initialPassword:text(data,'password'),kind:'human'});return;}
    if(action==='assignRole'){
      const kind=text(data,'scope');await this.call('/role-assignments','POST',{userId:text(data,'user_id'),role:text(data,'role'),scope:{kind,regionId:kind==='region'?text(data,'region_id'):null,branchIds:kind==='branches'?[text(data,'branch_id')]:[]}});return;
    }
    if(action==='equipment'){
      await this.call('/equipment','POST',{branchId:text(data,'branch_id'),spaceId:null,typeId:text(data,'type_id'),name:text(data,'name'),serialNumber:text(data,'serial')||null,installedOn:text(data,'day')||null,fields:{},fileIds:[]});return;
    }
    if(action==='setupMeter'){
      const branchId=text(data,'branch_id'),resource=this.state?.catalog.find(c=>c.id===text(data,'resource_id'));
      if(!resource?.baseUnitId)throw new Error('Для ресурса не определена единица.');
      const signature=JSON.stringify(data),step=this.setupSteps.get(signature)||{register:crypto.randomUUID()};this.setupSteps.set(signature,step);
      if(!step.point){const p=await this.call<Schema['MeteringPoint']>('/metering-points','POST',{name:text(data,'serial')+' · '+resource.name,resourceId:resource.id,unitId:resource.baseUnitId,branchIds:[branchId],parentId:null,aggregationRole:'independent',primarySource:'registers',fields:{}});step.point=p.id;}
      if(!step.meter){const m=await this.call<Schema['Meter']>('/meters','POST',{serialNumber:text(data,'serial'),manufacturer:text(data,'manufacturer'),model:text(data,'model'),resourceId:resource.id,verificationDueOn:text(data,'verification')||null,fileIds:[]});step.meter=m.id;}
      if(!step.installation){const i=await this.call<Schema['Installation']>('/installations','POST',{meteringPointId:step.point,meterId:step.meter,installedAt:new Date(text(data,'day')+'T00:00:00+03:00').toISOString(),coefficient:'1',registers:[{id:step.register,name:'Основной',tariffZone:'total',unitId:resource.baseUnitId,modulus:null}],initialValues:[{registerId:step.register,value:text(data,'value')}]});step.installation=i.id;}
      return;
    }
    if(action==='tariff'){
      const resource=this.state?.catalog.find(c=>c.id===text(data,'resource_id'));if(!resource?.baseUnitId)throw new Error('Выберите ресурс.');
      const point=this.points.find(p=>p.resourceId===resource.id&&p.branchIds.includes(text(data,'branch_id')));if(!point)throw new Error('Сначала установите счётчик выбранного ресурса в отделении.');
      const tariff=await this.call<Schema['Tariff']>('/tariffs','POST',{name:text(data,'name'),resourceId:resource.id,unitId:resource.baseUnitId,zone:'total',rate:text(data,'rate'),currency:'RUB',vatMode:'included',vatRate:'0'});
      const assignments=await this.all<Schema['TariffAssignment']>('/tariff-assignments');
      const from=new Date(text(data,'day')+'T00:00:00+03:00').toISOString();
      const old=assignments.find(a=>a.meteringPointId===point.id&&Date.parse(a.period.from)<=Date.parse(from)&&(!a.period.to||Date.parse(a.period.to)>Date.parse(from)));
      const replacement={meteringPointId:point.id,tariffId:tariff.id,period:{from,to:old?.period.to||null},reason:'Назначение тарифа через интерфейс'};
      if(old)await this.call(`/tariff-assignments/${old.id}/correct`,'POST',{replacement,reason:'Изменение тарифа с сохранением истории'},old.version);
      else await this.call('/tariff-assignments','POST',replacement);
      return;
    }
    if(action==='resource'){
      await this.call('/resources','POST',{code:crypto.randomUUID(),name:text(data,'name'),dimension:text(data,'dimension'),baseUnitId:text(data,'unit_id')});return;
    }
    if(action==='catalog'){
      const kind=text(data,'kind');const definition=this.catalogs.find(c=>kindNames[c.kind]===kind||kind==='custom:'+c.id);
      if(!definition)throw new Error('Редактор ресурсов, тарифов и пользовательских схем подключается отдельно.');
      const old=this.state?.catalog.find(c=>c.id===text(data,'id'));
      await this.call(`/catalogs/${definition.id}/entries${old?'/'+old.id:''}`,old?'PUT':'POST',{code:old?this.entries.find(e=>e.id===old.id)?.code:crypto.randomUUID(),name:text(data,'name'),fields:{}},old?.version??definition.version);return;
    }
    if(action==='recalculate'){
      const month=text(data,'month');const [year,index]=month.split('-').map(Number);const offset=3*60*60*1000;const start=new Date(Date.UTC(year,index-1,1)-offset);const end=new Date(Date.UTC(year,index,1)-offset);
      await this.call('/calculation-runs','POST',{branchIds:text(data,'branchId')?[text(data,'branchId')]:[],period:{from:start.toISOString(),to:end.toISOString()},reason:'Пересчёт из интерфейса'});return;
    }
    throw new Error('Это действие пока не подключено к API.');
  }
}
export {statusNames};
