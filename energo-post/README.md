# Энергоэффективность отделений почтовой связи

Приложение со строгим разделением Clean Architecture и реализованным доменным ядром согласованного контракта. Backend: .NET 10, ASP.NET Core, EF Core, PostgreSQL. Frontend: React 19, TypeScript, Vite. Домен содержит агрегаты, переходы, исторические версии, расчёты и проверки. Из 263 операций HTTP подключено 136 операций, включая Access, регионы, карточки и историю отделений и помещений, оборудование, посещаемость, узлы учёта и история первичных источников, приборы, поверки и установки с регистрами, показания и прямые объёмы с ревизиями, справочники и их позиции, единицы измерения, тарифы и их назначения, правила распределения, ресурсы и сведения о доступности модулей. Карта реализации: [домен](docs/domain-implementation.md).

## Сервис в интернете

[Открыть MVP](https://5-35-86-107.sslip.io/). Сервис отвечает по HTTPS; API и проверка готовности PostgreSQL доступны. Данные для входа жюри передаются отдельно через Codenrock.

## Посмотреть подключённый интерфейс

Оригинальный интерфейс перенесён в `web` и подключён к настоящему API, PostgreSQL и Worker. Для локального просмотра с синтетическими данными при запущенном Docker Desktop:

```sh
./scripts/preview.sh
```

Откройте [приложение](http://localhost:8081). Логин - `preview@energo.local`, сгенерированный пароль находится в локальном `.preview/preview.env` (`BOOTSTRAP_ADMIN_PASSWORD`). Этот файл исключён из Git и Docker build context. Повторный запуск сохраняет данные; остановка - `docker compose --env-file .preview/preview.env -f compose.yaml -f compose.preview.yaml -p energo-preview stop`.

Сценарии, ограничения и результаты проверок: [подключение интерфейса](docs/frontend-integration.md). Preview использует отдельный Compose-проект и предназначен для localhost.

## Запуск

Из корня репозитория при работающем Docker Desktop с Linux containers:

```sh
docker compose up --build
```

Откройте [локальное приложение](http://localhost:8081). Compose запускает PostgreSQL, применяет миграцию отдельным Migrator, затем запускает Api, Worker и web. Опубликован только localhost-порт frontend. PostgreSQL имеет persistent volume.

Для настройки скопируйте `.env.example` в `.env`. Значения по умолчанию предназначены только для локальной разработки. Перед развёртыванием замените пароль и signing key, настройте HTTPS и production environment; локальный compose не является готовой production-конфигурацией.

Чтобы создать первого администратора в пустой БД через Compose, заполните в `.env` обе переменные `BOOTSTRAP_ADMIN_EMAIL` и `BOOTSTRAP_ADMIN_PASSWORD` (12-128 символов). Migrator передаёт их в существующий bootstrap; при наличии пользователей новая учётная запись не создаётся. Пароль не имеет значения по умолчанию. В базовом Compose HTTP-вход через Docker nginx требует дополнительной настройки (локальный preview выше уже настраивает TLS между nginx и API): текущая политика разрешает незашифрованный вход только при прямом loopback-подключении к API, а прокси приходит из контейнерной сети. Само создание администратора это ограничение не снимает.

Дополнительная проверка зависимости Lua в контейнере:

```sh
docker compose --profile tools run --rm runner-check
```

## Проекты backend

| Проект | Назначение | ProjectReference |
|---|---|---|
| Energo.Domain | Агрегаты, инварианты, события | нет |
| Energo.Application | Use cases и порты | Domain |
| Energo.Contracts | HTTP DTO | нет |
| Energo.ScriptProtocol | IPC DTO для Lua | нет |
| Energo.Infrastructure | EF/Npgsql, Identity storage, адаптеры | Application, ScriptProtocol |
| Energo.Presentation | HTTP/auth/DTO mapping | Application, Contracts |
| Energo.Api | Composition root веб-хоста | Presentation, Infrastructure |
| Energo.Worker | Composition root фонового хоста | Application, Infrastructure |
| Energo.Migrator | Одноразовое применение миграций | Infrastructure |
| Energo.ScriptRunner | Отдельный Lua-процесс | ScriptProtocol |

Внутренние слои не имеют NuGet- и FrameworkReference-зависимостей. Infrastructure подключается к Api только для регистрации в composition root. Контроллеры и endpoints находятся в Presentation и не могут использовать EF. Подробнее: [архитектура](docs/architecture.md).

## Frontend

`web/src/domain` → независимые модели; `application` → сценарии и порты; `infrastructure` → HTTP и генерируемые DTO; `presentation` → React-компоненты; `app` → связывание зависимостей. Проверка `npm run architecture` запрещает обратные импорты и fetch вне адаптеров.

## Локальная разработка без контейнеров приложения

Нужны .NET SDK 10.0.401 (или совместимый patch той же feature band), Node 22.12+ и PostgreSQL 18. Рекомендуемый Node указан в `.node-version`.

```sh
dotnet tool restore
dotnet restore Energo.slnx --locked-mode
dotnet build Energo.slnx -c Release --no-restore
dotnet test Energo.slnx -c Release --no-build --no-restore
```

Для PostgreSQL в Docker с портом на loopback:

```sh
docker compose -f compose.yaml -f compose.dev.yaml up -d db
```

В PowerShell задайте настройки текущего процесса и примените миграцию:

```powershell
$env:ConnectionStrings__Database = 'Host=localhost;Port=5432;Database=energo;Username=energo;Password=local-development-only-change-me'
$env:Jwt__SigningKey = 'local-development-key-change-before-deployment-64-characters-long'
dotnet run --project src/Energo.Migrator
dotnet run --project src/Energo.Api
```

В другом терминале:

```sh
cd web
npm ci
npm run dev
```

Vite проксирует `/api`, `/health`, `/openapi` на localhost:8080. CORS не требуется для этого same-origin сценария. В Docker проксирование выполняет nginx.

## Контракт и миграции

Источник истины: [OpenAPI YAML](contracts/openapi.yaml), эквивалентный [JSON](contracts/openapi.json). API отдаёт JSON по `/openapi/v1.json`; это полный проектируемый контракт, а не перечень готовых функций.

Генерация frontend-типов:

```sh
cd web
npm run generate
```

Миграции принадлежат Persistence. Не использовать EnsureCreated и не применять migrations из Api/Worker:

```sh
dotnet ef migrations add Name --project src/Energo.Persistence --startup-project src/Energo.Persistence --output-dir Persistence/Migrations
dotnet ef migrations has-pending-model-changes --project src/Energo.Persistence --startup-project src/Energo.Persistence
```

Начальная миграция создаёт Identity-таблицы в схеме access, outbox в exchange и btree_gist. [Идемпотентный SQL начальной миграции](docs/initial-schema.sql) приложен. BusinessStorage создаёт бизнес-таблицы по отдельным EF-моделям хранения и ограничения периодов. SessionStorage и UserActivation добавляют хранение сессий, ограничение попыток входа и признак активности пользователей. AccessUserCommands добавляет версии пользователей, уникальность нормализованного email и путь ресурса в ключе идемпотентности.

## Проверки

`./scripts/verify.ps1` восстанавливает зависимости, собирает backend, выполняет тесты и Lua self-test, собирает frontend. Для репозитория хакатона CI отключён; проверки выполняются локально.

Фактические результаты и ограничения: [verification.md](docs/verification.md). Версии и назначение библиотек: [dependencies.md](docs/dependencies.md).

## Реализованная граница

Доступны `/api/v1/auth/login`, `/api/v1/auth/refresh`, `/api/v1/auth/logout` и `/api/v1/me`. Для первого входа передайте Migrator переменные `BootstrapAdministrator__Email` и `BootstrapAdministrator__Password`. Он создаёт сетевого администратора, только если пользователей ещё нет. Для HTTPS-входа настройте точные origin фронтенда через `Auth__AllowedOrigins__0` и последующие индексы. Локальные HTTP-сессии доступны при прямом loopback-подключении к API в Development с разрешённого origin. Сетевому администратору доступны создание, чтение карточки, изменение и архивирование пользователя, а также сброс пароля. Администраторам также доступны создание, просмотр карточки и отзыв назначения роли в рамках своей области. Списки пользователей и назначений ролей поддерживают фильтры, сортировку и подписанные курсоры. Интеграционные токены выдаются и отзываются администраторами. Повтор выдачи с тем же ключом и телом возвращает 409 tokenAlreadyIssued без токена. Для ротации выдайте новый токен с новым ключом и отзовите прежний. В локальном preview подключён синтетический набор бизнес-данных.

Worker обрабатывает запуски расчёта из outbox и публикует строки потребления с версией входов. Статус задания доступен по адресу, возвращённому API. Успешное задание предоставляет зафиксированный аналитический результат. Опубликованные строки доступны по `GET /api/v1/consumption-lines`, в том числе с фильтром `inputVersion`. [Настройка опубликованных порогов показаний](docs/reading-thresholds.md). Автоматический пересчёт после принятия измерений включается настройкой [служебного субъекта Worker](docs/outbox-delivery.md). ScriptRunner проверяет MoonSharp через `--self-test`; пользовательское исполнение отключено до реализации IPC supervisor, лимитов и проверки self-only patch. Порты для небезопасного произвольного исполнения не открыты.

Актуальная проверка локального снимка, исправления и оставшиеся блокеры: [аудит бэкенда от 1 декабря 2026](docs/backend-audit-2026-12-01.md).
