# Границы Clean Architecture

## Направление зависимостей

```mermaid
flowchart TD
  Api --> Presentation
  Api --> Infrastructure
  Worker --> Application
  Worker --> Infrastructure
  Migrator --> Infrastructure
  Presentation --> Application
  Presentation --> Contracts
  Infrastructure --> Application
  Infrastructure --> ScriptProtocol
  Infrastructure --> Persistence
  Application --> Domain
  ScriptRunner --> ScriptProtocol
```

Стрелки показывают compile-time ProjectReference. Api, Worker и Migrator — composition roots, а не место бизнес-логики. В Presentation запрещены ссылки на Infrastructure даже через using/полное имя. Статический граф проверяется тестом: добавить новый проект или разрешённую связь можно только явным изменением архитектурного правила.

Domain не знает ни EF, ни JSON, ни HttpContext, ни DI. Application не зависит от ASP.NET, EF, DTO, MoonSharp и контейнера DI. Handlers получают порты через конструктор; их регистрация выполняется во внешнем host. Бизнес-валидация принадлежит Domain/Application; JSON-format validation — Presentation.

Contracts не зависит от Domain. Не сериализовать агрегаты напрямую и не ставить JsonPropertyName/Key/Column на доменные сущности. Для EF использовать Fluent API или отдельные persistence records с маппингом. IQueryable, DbSet, ClaimsPrincipal и DynValue не проходят через порты Application.

## Модульный монолит

Для девяти модулей подготовлены каталоги Domain/Modules и Application/Modules: Access, Registry, Customization, Metering, Calculation, Maintenance, Analytics, Automation, Exchange. Текущий каркас не выдумывает бизнес-агрегаты заранее и не заменяет их универсальным CRUD.

Команда модуля изменяет только его агрегаты. Межмодульные изменения выполняются через use cases владельца либо outbox, а не через доступ к чужому DbSet. Первичные наблюдения, расчётные версии и аналитические проекции остаются разными моделями. Репозитории добавляются для конкретных агрегатов, универсальный IRepository<T> не вводится по умолчанию.

IUnitOfWork — порт транзакционной фиксации. EfUnitOfWork сохраняет изменения одного scoped DbContext. Audit/outbox текущей команды должны быть добавлены до CommitAsync. Если требуется несколько SaveChanges в одной бизнес-транзакции, отдельный transaction boundary добавляется в Application-порт; не открывать DbTransaction из endpoint.

## HTTP и авторизация

Presentation маппит HTTP DTO в команду, вызывает handler и преобразует результат в response. Api/Program только конфигурирует middleware и DI. JWT validation настроена, fallback authorization требует аутентификации; анонимны только technical metadata, contract и health.

Валидный JWT ещё не означает доступ к отделению. До реализации business endpoints требуется permission+scope policy, проверяемая в Application на каждом действии и до агрегации. Текущий каркас не даёт пользователю административные права из arbitrary claims.

## Lua

ScriptProtocol — внешний wire-контракт, независимый от Domain. Infrastructure должен преобразовывать Application-запросы в IPC DTO, а результат в self-only patch, валидируемый use case текущего агрегата. Application не получает исходный MoonSharp object.

Исполнитель нельзя подключать внутрь Api через вызов Script.Run. Он остаётся отдельным процессом. Пока supervisor/IPC не реализованы, ScriptRunner принимает только --self-test, возвращает executionEnabled=false и завершает любой другой запуск с кодом 2. Это честная граница каркаса, а не реализация sandbox.

## Frontend

```mermaid
flowchart TD
  app --> presentation
  app --> infrastructure
  app --> application
  presentation --> application
  presentation --> domain
  infrastructure --> application
  infrastructure --> domain
  application --> domain
```

domain/application — чистый TypeScript без React/fetch/генерируемых HTTP DTO. infrastructure/http содержит openapi-fetch и generated schema. presentation получает use case или функцию через props/context. app создаёт адаптеры и связывает их с use cases. src/main.tsx только монтирует React.

На текущем техническом сценарии это показано полностью: SystemStatusPage → CheckReadiness → ReadinessGateway ← HttpReadinessGateway. Генерируемые DTO не объявляются доменными моделями. Новые бизнес-сценарии следуют этому направлению.

## Защита правил

Backend architecture tests проверяют ProjectReference, отсутствие package/framework references во внутренних сборках и размещение EF/MoonSharp только в адаптерах. Frontend AST-проверка анализирует imports/exports/dynamic imports и запрещает зависимости против графа, сторонние пакеты во внутренних слоях и fetch в Presentation. Это автоматизированные ограничения, не замена ревью поведения и бизнес-транзакций.
