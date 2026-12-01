import type { EnergyGateway } from './ports/EnergyGateway';
import type { CommandData } from '../domain/Energy';
export class EnergyWorkspace {
  constructor(private readonly gateway:EnergyGateway) {}
  load=()=>this.gateway.load();
  execute=(action:string,data?:CommandData)=>this.gateway.execute(action,data);
  login=(email:string,password:string)=>this.gateway.login(email,password);
  logout=()=>this.gateway.logout();
}
