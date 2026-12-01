export interface Branch { id:string; version:string; code:string; city:string; region:string; regionId:string; address:string; area:number; floors:number; hours:string; person:string; visitors:number; type_id:string; photo:string; equipment:string[]; params:Record<string,string> }
export interface CatalogEntry { id:string; kind:string; name:string; unit:string; rate:number; dtype:string; version:string }
export interface Reading { id:string; version:string; branch_id:string; resource_id:string; day:string; value:number; usage:number|null; cost:number|null; state:string }
export interface Work { id:string; version:string; branch_id:string; work_id:string; day:string; person:string; note:string; done:boolean; status:string; title:string; checklist:{id:string;label:string;required:boolean}[] }
export interface Monthly { branch_id:string; resource_id:string; volume:number; cost:number; complete:boolean }
export interface Register { id:string; installationId:string; branchId:string; resourceId:string; label:string }
export interface EnergyState { role:string; roles:Record<string,{label:string;name:string;access:string[]}>; userId:string; branches:Branch[]; catalog:CatalogEntry[]; readings:Reading[]; tasks:Work[]; monthly:Record<string,Monthly[]>; months:string[]; today:string; registers:Register[]; users:{id:string;name:string}[]; regions:{id:string;name:string}[]; pendingJobs:number }
export type CommandData=Record<string,unknown>;
