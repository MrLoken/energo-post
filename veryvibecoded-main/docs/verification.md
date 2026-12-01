# Проверка домена и каркаса

Проверки выполнены 29 ноября 2026 года. Последнее изменение — доменные модули и их тесты. Это проверка бизнес-правил в памяти, проектов и технического хоста, не приёмка бизнес-сценариев полного HTTP API с PostgreSQL.

| Проверка | Результат |
|---|---|
| Restore NuGet с lock-файлами | Успешно, все 13 проектов |
| Release build | Успешно, без ошибок и предупреждений |
| Архитектурные тесты backend | 10 пройдено |
| Тесты Domain | 70 пройдено, включая расчёты, ревизии, переходы, Lua patch, области, импорт и календарь |
| ASP.NET integration tests | 3 пройдено: live, недоступная БД, выдача контракта |
| InitialInfrastructure migration | Сгенерирована, snapshot согласован с моделью |
| Идемпотентный SQL миграции | Сгенерирован в initial-schema.sql |
| MoonSharp self-test | Успешно, executionEnabled=false |
| TypeScript-клиент из OpenAPI | Сгенерирован |
| Frontend архитектурные импорты | Успешно, 9 исходных файлов и 11 импортов |
| TypeScript strict + Vite production build | Успешно на Node 22.23.5 |
| NuGet vulnerable audit с транзитивными пакетами | Уязвимых пакетов по доступной базе не обнаружено |
| npm production audit | 0 vulnerabilities |
| Compose base и dev override | Обе конфигурации валидны |
| SDK Docker image 10.0.401 | Manifest доступен |

Рабочая среда: .NET SDK 10.0.401, Node 22.23.5 установлен только в служебный каталог work, системный Node не заменялся. Точные версии библиотек зафиксированы в lock-файлах.

После реализации домена повторно выполнены:

```sh
dotnet build Energo.slnx -c Release --no-restore --nologo
dotnet test Energo.slnx -c Release --no-build --no-restore --nologo
# в web
npm ci --ignore-scripts
npm run build
```

Итого 83 теста: 70 Domain + 10 Architecture + 3 API. Полная Release-сборка без предупреждений и ошибок. Frontend: проверка направлений импортов, strict TypeScript и Vite успешны; npm ci сообщил 0 уязвимостей. Контракт и сгенерированные TS-типы не менялись. Строки о миграции, MoonSharp self-test, Compose и NuGet-аудите относятся к ранее выполненной проверке каркаса; в этом изменении эти компоненты не модифицировались. Новых зависимостей нет.

## Что не проверено

Docker daemon на компьютере недоступен. Поэтому образы не собирались, PostgreSQL-контейнер не запускался, миграция не применялась к живой PostgreSQL и полный Compose smoke-test не выполнялся. Конфигурация, генерация SQL, модель EF и технический ASP.NET host проверены отдельно.

Worker ещё не обрабатывает outbox. Пользовательское исполнение Lua, IPC supervisor, авторизация по регионам и бизнес-эндпоинты остаются следующими этапами реализации. Наличие пакетов, схемы Identity и JWT middleware не означает готовую систему входа.

Политика «permission + scope» и self-only patch проверены как доменные правила. Это не заменяет подключение policy handlers в Application/Presentation и sandbox процесса. EF-репозитории бизнес-агрегатов, восстановление их сохранённого состояния и миграции бизнес-таблиц ещё не реализованы; см. [границы домена](domain-implementation.md).

## Воспроизведение

Из корня: `./scripts/verify.ps1`. Для полного окружения при запущенном Docker: `docker compose up --build`, затем открыть localhost:8081 и нажать проверку подключения. Отдельно проверить `docker compose --profile tools run --rm runner-check`.
