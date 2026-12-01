import type { CommandData, EnergyState, ImportReport } from '../../domain/Energy';
export interface EnergyGateway {
  load():Promise<EnergyState>;
  execute(action:string,data?:CommandData):Promise<EnergyState|ImportReport|void>;
  login(email:string,password:string):Promise<void>;
  logout():Promise<void>;
}
