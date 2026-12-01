import { useState } from 'react';
import type { SystemReadiness } from '../domain/SystemReadiness';

type Props = { checkReadiness: () => Promise<SystemReadiness> };
const labels: Record<SystemReadiness, string> = {
  ready: 'API и база данных готовы',
  notReady: 'API доступен, база данных не готова',
  unreachable: 'API недоступен'
};

export function SystemStatusPage({ checkReadiness }: Props) {
  const [status, setStatus] = useState('Не проверено');
  const [busy, setBusy] = useState(false);

  async function check() {
    setBusy(true);
    try { setStatus(labels[await checkReadiness()]); }
    finally { setBusy(false); }
  }

  return <main>
    <p className="eyebrow">Энергоэффективность отделений</p>
    <h1>Основа проекта готова</h1>
    <p>React и TypeScript подключены. Бизнес-сценарии ещё не реализованы.</p>
    <button disabled={busy} onClick={() => void check()}>Проверить подключение</button>
    <p role="status">{busy ? 'Проверяем…' : status}</p>
    <a href="/openapi/v1.json">Открыть контракт API</a>
  </main>;
}
