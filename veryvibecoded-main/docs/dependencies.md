# Зависимости и воспроизводимость

## Backend

Версии задаются только в Directory.Packages.props; csproj содержит PackageReference без Version. У каждого проекта есть packages.lock.json; CI и Docker восстанавливают с --locked-mode. Внутренние Domain/Application и транспортные Contracts/ScriptProtocol не имеют NuGet или FrameworkReference.

| Пакет | Версия | Проект и назначение |
|---|---|---|
| Microsoft.EntityFrameworkCore | 10.0.15 | Infrastructure, ORM |
| Microsoft.EntityFrameworkCore.Design | 10.0.15 | Infrastructure, PrivateAssets=all, миграции |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | Infrastructure, PostgreSQL provider |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.15 | Infrastructure, локальные учётные записи |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.15 | Presentation, проверка access token |
| Microsoft.Extensions.Hosting | 10.0.15 | Worker и Migrator |
| MoonSharp | 2.0.0 | Только ScriptRunner |
| Microsoft.NET.Test.Sdk | 18.12.0 | Тестовые проекты |
| xunit | 2.9.3 | Тесты |
| xunit.runner.visualstudio | 4.0.1 | Runner тестов, PrivateAssets=all |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.15 | Тест реального ASP.NET host |

dotnet-ef закреплён в локальном tool manifest на 10.0.15. SDK — global.json: 10.0.401/latestPatch. Не требуется глобальная установка EF CLI.

## Frontend

React/ReactDOM 19.3.1, TypeScript 5.9.3, Vite 7.3.8, React plugin 5.2.0, openapi-fetch 0.15.0, openapi-typescript 7.10.1. Типы React закреплены отдельно. Все прямые версии точные, транзитивные — package-lock.json. Использовать npm ci, не удалять lock для исправления конфликта.

Node >=22.12.0; фактически проверен 22.23.5. Системный Node пользователя не изменялся. Vite требует современный runtime; не понижать библиотеку только ради старого системного Node.

## Обновление

Обновлять совместимые EF/Identity/JWT в пределах .NET 10, учитывать минимальную EF-версию Npgsql. После изменения восстановить lock, выполнить сборку, архитектурные тесты, API tests, проверку snapshot миграции и frontend build. NuGetAudit включён для транзитивных зависимостей; warnings считаются errors. Для npm выполнять audit и не применять --force автоматически.

Лицензии основных зависимостей: .NET/EF/React/openapi — MIT, TypeScript — Apache-2.0, PostgreSQL/Npgsql — PostgreSQL License, MoonSharp — BSD-3-Clause. Полные транзитивные списки должны проверяться при обновлении lock; подключение новых AI-моделей отдельно требует проверки лицензии выбранной модели.

## Первичные источники

- [Clean Architecture в документации Microsoft](https://learn.microsoft.com/en-us/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures)
- [Npgsql EF Core provider](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL)
- [Требования Vite к Node](https://vite.dev/guide/)
- [Ограничения sandbox MoonSharp](https://www.moonsharp.org/sandbox.html)
