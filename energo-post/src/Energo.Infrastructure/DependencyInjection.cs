using Energo.Infrastructure.Calculation;
using Energo.Application.Modules.Calculation;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Metering;
using Energo.Infrastructure.Customization;
using Energo.Infrastructure.Analytics;
using Energo.Application.Modules.Registry;
using Energo.Infrastructure.Registry;
using Energo.Infrastructure.Metering;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Health;
using Energo.Persistence.Identity;
using Energo.Persistence;
using Energo.Infrastructure.Time;
using Energo.Infrastructure.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Energo.Infrastructure;
public static class DependencyInjection
{
    public static IServiceCollection AddCalculationWorker(this IServiceCollection services, Guid? serviceSubjectId = null)
    {
        if (serviceSubjectId == Guid.Empty)
            throw new ArgumentException("The calculation service subject ID must be nonempty.", nameof(serviceSubjectId));
        services.TryAddScoped<ICurrentActor, WorkerActor>();
        services.TryAddScoped<IntegrationTokens>();
        services.TryAddScoped<ScopedRoleAccess>();
        services.AddSingleton(new CalculationInvalidationOptions(serviceSubjectId));
        services.AddScoped<CalculationExecution>();
        services.AddScoped<InvalidationScheduler>();
        services.AddHostedService<CalculationWorker>();
        return services;
    }

    public static IServiceCollection AddExchangeMaintenanceWorker(this IServiceCollection services)
    {
        services.AddHostedService<Energo.Infrastructure.Exchange.ExpiredCommandCleanupWorker>();
        return services;
    }

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddDbContext<EnergoDbContext>(o => o.UseNpgsql(connectionString));
        services.AddIdentityCore<AppUser>(o =>
        {
            o.Password.RequiredLength = 12;
            o.Password.RequireDigit = false;
            o.Password.RequireLowercase = false;
            o.Password.RequireUppercase = false;
            o.Password.RequireNonAlphanumeric = false;
            o.User.RequireUniqueEmail = true;
        })
            .AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<EnergoDbContext>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<PersistenceSession>();
        services.AddScoped<Energo.Application.Modules.Exchange.IOutboxStore, Energo.Infrastructure.Exchange.PostgresOutboxStore>();
        services.AddScoped<Energo.Application.Modules.Exchange.IExpiredCommandStore, Energo.Infrastructure.Exchange.PostgresExpiredCommandStore>();
        services.AddScoped<Energo.Application.Modules.Exchange.ExpiredCommandCleanup>();
        services.AddScoped<PostgresSessionStore>();
        services.AddScoped<AdministratorBootstrap>();
        services.AddScoped<AccessCommandTransaction>();
        services.AddScoped<IIntegrationTokenStore, PostgresIntegrationTokenStore>();
        services.AddScoped<IRegionStore, PostgresRegionStore>();
        services.AddScoped<IBranchStore, PostgresBranchStore>();
        services.AddScoped<IBranchHistoryStore, PostgresBranchHistoryStore>();
        services.AddScoped<ISpaceStore, PostgresSpaceStore>();
        services.AddScoped<IEquipmentStore, PostgresEquipmentStore>();
        services.AddScoped<Energo.Application.Modules.Maintenance.INotificationStore, Energo.Infrastructure.Maintenance.PostgresNotificationStore>();
        services.AddScoped<Energo.Application.Modules.Maintenance.IWorkOrderStore, Energo.Infrastructure.Maintenance.PostgresWorkOrderStore>();
        services.AddScoped<IMeteringPointStore, PostgresMeteringPointStore>();
        services.AddScoped<ISourceRuleStore, PostgresSourceRuleStore>();
        services.AddScoped<IMeterStore, PostgresMeterStore>();
        services.AddScoped<IVerificationStore, PostgresVerificationStore>();
        services.AddScoped<IInstallationStore, PostgresInstallationStore>();
        services.AddScoped<IReadingStore, PostgresReadingStore>();
        services.TryAddSingleton(new PublishedReadingThresholds([]));
        services.AddScoped<IPeriodVolumeStore, PostgresPeriodVolumeStore>();
        services.AddScoped<ITariffStore, PostgresTariffStore>();
        services.AddScoped<ITariffAssignmentStore, PostgresTariffAssignmentStore>();
        services.AddScoped<IAllocationStore, PostgresAllocationStore>();
        services.AddScoped<IAnomalyRuleStore, PostgresAnomalyRuleStore>();
        services.AddScoped<IAnomalyJournalStore, PostgresAnomalyJournalStore>();
        services.AddScoped<ICalculationInputStore, PostgresCalculationInputStore>();
        services.AddScoped<ICalculationInvalidationEvents, PostgresCalculationInvalidationEvents>();
        services.AddScoped<CalculationInvalidations>();
        services.AddScoped<ICalculationRunStore, PostgresCalculationRunStore>();
        services.AddScoped<IPublishedConsumptionStore, PostgresPublishedConsumptionStore>();
        services.AddScoped<IAttendanceStore, PostgresAttendanceStore>();
        services.AddScoped<ISpaceHistoryStore, PostgresSpaceHistoryStore>();
        services.AddScoped<ICatalogStore, PostgresCatalogStore>();
        services.AddScoped<IBranchSchemaStore, PostgresBranchSchemaStore>();
        services.AddScoped<ICatalogEntryStore, PostgresCatalogEntryStore>();
        services.AddScoped<IUnitStore, PostgresUnitStore>();
        services.AddScoped<IResourceStore, PostgresResourceStore>();
        services.AddScoped<IAccessDirectoryReader, PostgresAccessDirectoryReader>();
        services.AddScoped<IRoleAdministrationStore, PostgresRoleAdministrationStore>();
        services.AddScoped<IUserAdministrationStore, PostgresUserAdministrationStore>();
        services.AddScoped<ISessionStore>(provider => provider.GetRequiredService<PostgresSessionStore>());
        services.AddScoped<ICurrentAccessReader>(provider => provider.GetRequiredService<PostgresSessionStore>());
        services.AddAggregateRepositories();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
