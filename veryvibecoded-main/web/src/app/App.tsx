import { EnergyWorkspace } from '../application/EnergyWorkspace';
import { HttpEnergyGateway } from '../infrastructure/http/HttpEnergyGateway';
import { EnergyApp } from '../presentation/EnergyApp';
const workspace=new EnergyWorkspace(new HttpEnergyGateway());
export function App(){return <EnergyApp workspace={workspace}/>;}
