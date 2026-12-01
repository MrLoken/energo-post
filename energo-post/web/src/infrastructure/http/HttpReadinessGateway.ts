import type { ReadinessGateway } from '../../application/ports/ReadinessGateway';
import type { SystemReadiness } from '../../domain/SystemReadiness';

export class HttpReadinessGateway implements ReadinessGateway {
  constructor(private readonly request: typeof fetch = fetch) {}

  async check(signal?: AbortSignal): Promise<SystemReadiness> {
    try {
      const response = await this.request('/health/ready', { signal });
      return response.ok ? 'ready' : 'notReady';
    } catch (error) {
      if (signal?.aborted) throw error;
      return 'unreachable';
    }
  }
}
