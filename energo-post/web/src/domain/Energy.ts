export interface Branch { id:string; version:string; code:string; city:string; region:string; regionId:string; address:string; area:number; floors:number; hours:string; person:string; visitors:number; type_id:string; photo:string; equipment:string[]; params:Record<string,string> }
export interface CatalogEntry { id:string; kind:string; name:string; unit:string; rate:number; dtype:string; version:string; baseUnitId?:string }
export interface Reading { id:string; version:string; branch_id:string; resource_id:string; day:string; value:string|number; usage:number|null; cost:number|null; state:string }
export interface Work { id:string; version:string; branch_id:string; work_id:string; day:string; person:string; note:string; done:boolean; status:string; title:string; checklist:{id:string;label:string;required:boolean}[] }
export interface Monthly { branch_id:string; resource_id:string; volume:number; cost:number; complete:boolean; perVisitor?:number|null; perArea?:number|null }
export interface Register { id:string; installationId:string; branchId:string; resourceId:string; label:string }
export interface EnergyState { role:string; roles:Record<string,{label:string;name:string;access:string[]}>; userId:string; branches:Branch[]; catalog:CatalogEntry[]; readings:Reading[]; tasks:Work[]; monthly:Record<string,Monthly[]>; months:string[]; today:string; registers:Register[]; users:{id:string;name:string}[]; regions:{id:string;name:string}[]; pendingJobs:number; catalogDefinitions?:{id:string;name:string;version:string}[]; units?:{id:string;code:string;dimension:string}[] }
export type CommandData=Record<string,unknown>;

export interface ImportReading {register_id:string;day:string;value:string}
export interface ImportReport {accepted:number;errors:{row:number;message:string}[]}
