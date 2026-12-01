import { EnergyWorkspace } from '../application/EnergyWorkspace';
import { HttpEnergyGateway } from '../infrastructure/http/HttpEnergyGateway';
import { StaticEnergyGateway } from '../infrastructure/http/StaticEnergyGateway';
import { EnergyApp } from '../presentation/EnergyApp';
const demo=import.meta.env.MODE==='pages';
const gateway=demo?new StaticEnergyGateway(new URL('demo-state.json',document.baseURI).href):new HttpEnergyGateway();
const workspace=new EnergyWorkspace(gateway);
export function App(){return <EnergyApp workspace={workspace} demo={demo}/>;}
