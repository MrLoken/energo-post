import type { SystemReadiness } from '../../domain/SystemReadiness';

export interface ReadinessGateway {
  check(signal?: AbortSignal): Promise<SystemReadiness>;
}
