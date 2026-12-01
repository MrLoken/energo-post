import type { CommandData, EnergyState } from '../../domain/Energy';
export interface EnergyGateway {
  load():Promise<EnergyState>;
  execute(action:string,data?:CommandData):Promise<EnergyState|void>;
  login(email:string,password:string):Promise<void>;
  logout():Promise<void>;
}
