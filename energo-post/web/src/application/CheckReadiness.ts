import type { ReadinessGateway } from './ports/ReadinessGateway';

export class CheckReadiness {
  constructor(private readonly gateway: ReadinessGateway) {}

  execute(signal?: AbortSignal) {
    return this.gateway.check(signal);
  }
}
