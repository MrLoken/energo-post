import type { EnergyGateway } from '../../application/ports/EnergyGateway';
import type { EnergyState } from '../../domain/Energy';

/** Публичный снимок вымышленных данных без сессии и серверных команд. */
export class StaticEnergyGateway implements EnergyGateway {
  constructor(private readonly snapshotUrl:string) {}
  async load():Promise<EnergyState>{
    const response=await fetch(this.snapshotUrl);
    if(!response.ok)throw new Error('Не удалось загрузить демонстрационные данные.');
    return await response.json() as EnergyState;
  }
  async execute():Promise<never>{throw new Error('Это демонстрация для просмотра. Изменения доступны в версии с сервером.');}
  async login():Promise<never>{throw new Error('В публичной демонстрации вход не требуется.');}
  async logout():Promise<never>{throw new Error('В публичной демонстрации нет учётной сессии.');}
}
