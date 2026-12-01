using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

public sealed class StorageMappingTests
{
    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    [Fact] public void Persistence_assembly_and_EF_model_do_not_reference_domain()
    {
        var assembly = typeof(EnergoDbContext).Assembly;
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a => a.Name is "Energo.Domain" or "Energo.Application" or "Energo.Infrastructure");
        using var db = new EnergoDbContext(new DbContextOptionsBuilder<EnergoDbContext>().UseNpgsql("Host=localhost;Database=model_only;Username=test").Options);
        Assert.DoesNotContain(db.Model.GetEntityTypes(), t => t.ClrType.Assembly == typeof(AggregateRoot).Assembly);
        Assert.All(db.Model.GetEntityTypes().Where(t => typeof(StorageRow).IsAssignableFrom(t.ClrType)),
            t => Assert.True(t.FindProperty(nameof(StorageRow.Version))!.IsConcurrencyToken));
    }
    [Fact] public void Accepted_and_pending_reading_revisions_roundtrip_without_new_events()
    {
        var author = Guid.NewGuid(); var reading = new Reading(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), At, new(At, null), 100.123456789012m, ObservationSource.Manual, author, At, false);
        reading.CorrectAt(At.AddDays(1), 200, ObservationSource.Import, true, false, new(author, At.AddDays(2), reading.Version, "Correction"));
        var row = StorageMapper.ToRow(reading);
        var deserialized = JsonSerializer.Deserialize<ReadingRow>(JsonSerializer.Serialize(row))!;
        var restored = StorageMapper.FromRow(deserialized);
        Assert.Equal(reading.Version, restored.Version); Assert.Empty(restored.Events);
        Assert.Equal(100.123456789012m, restored.Active!.Value); Assert.Equal(At, restored.MeasuredAt);
        Assert.Equal(ObservationState.Pending, restored.Revisions[1].State);
        restored.Confirm(false, true, new(Guid.NewGuid(), At.AddDays(2), restored.Version, "Reviewed"));
        Assert.Equal(200, restored.Active!.Value); Assert.Equal(100.123456789012m, reading.Active!.Value);
    }
    [Fact] public void Custom_field_discriminators_and_explicit_null_survive_storage()
    {
        var field = Guid.NewGuid(); var nullable = Guid.NewGuid(); var type = Guid.NewGuid();
        var schema = new EntitySchema(Guid.NewGuid(), type, 1, "Inspection", [new(field, "Count", FieldKind.Number), new(nullable, "Note", FieldKind.Text, nullable: true)]);
        schema.Publish(new(Guid.NewGuid(), At, schema.Version, "Publish"));
        var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Branches([Guid.NewGuid()]), new Dictionary<Guid, FieldValue> { [field] = new NumberValue(.123456789012m), [nullable] = new NullValue() });
        var row = StorageMapper.ToRow(record); var restored = StorageMapper.FromRow(JsonSerializer.Deserialize<CustomRecordRow>(JsonSerializer.Serialize(row))!);
        Assert.Equal(record.Scope.BranchIds, restored.Scope.BranchIds); Assert.Equal(record.Values[field], restored.Values[field]); Assert.IsType<NullValue>(restored.Values[nullable]);
        row.Values[field] = new("number", Number: 999); Assert.Equal(new NumberValue(.123456789012m), restored.Values[field]);
    }
    [Fact] public void Archived_state_is_restored_without_replaying_archive_command()
    {
        var region = new Region(Guid.NewGuid(), "test", "Region"); region.Retire(false, new(Guid.NewGuid(), At, region.Version, "Closed"));
        var restored = StorageMapper.FromRow(StorageMapper.ToRow(region)); Assert.True(restored.Archived); Assert.Equal(2, restored.Version); Assert.Empty(restored.Events);
        Assert.Throws<DomainException>(() => restored.Rename("Invalid", new(Guid.NewGuid(), At, restored.Version, "Change")));
    }
}

public sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE"))) Skip = "Set ENERGO_TEST_DATABASE to a dedicated PostgreSQL test database."; }
}
[CollectionDefinition("PostgreSQL", DisableParallelization = true)]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>;

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    public ServiceProvider Services { get; private set; } = null!;
    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE"); if (string.IsNullOrWhiteSpace(connection)) return;
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(connection);
        if (settings.Database is null || !settings.Database.StartsWith("energo_test", StringComparison.Ordinal)) throw new InvalidOperationException("Use a dedicated energo_test* database; tests never target application data.");
        var services = new ServiceCollection(); services.AddLogging(); services.AddInfrastructure(connection); Services = services.BuildServiceProvider();
        await using var scope = Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<EnergoDbContext>().Database.MigrateAsync();
    }
    public async Task DisposeAsync() { if (Services is not null) await Services.DisposeAsync(); }
}

[Collection("PostgreSQL")]
public sealed class PostgreSqlPersistenceTests(PostgreSqlFixture fixture)
{
    private static ChangeContext Context(AggregateRoot aggregate) => new(Guid.NewGuid(), DateTimeOffset.UtcNow, aggregate.Version, "Persistence integration test");
    private static Region NewRegion() => new(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Synthetic region");
    private async Task Create(Region region)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().Add(region, Context(region));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
    }
    [PostgreSqlFact] public async Task Migration_chain_is_applied_and_repository_commits_audit_and_outbox()
    {
        var region = NewRegion(); await Create(region);
        await using var scope = fixture.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var repository = scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>();
        var first = await repository.FindAsync(region.Id); Assert.NotNull(first); Assert.Same(first, await repository.FindAsync(region.Id));
        Assert.Empty(first.Events); Assert.Equal(1, first.Version);
        var audit = await db.Set<AuditEntryRow>().SingleAsync(a => a.EntityId == region.Id); Assert.Equal("created", audit.Action);
        Assert.True(await db.OutboxMessages.AnyAsync(o => o.Id == audit.Id));
        first.Rename("Updated", Context(first)); await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        Assert.Empty(first.Events);
        await using var verify = fixture.Services.CreateAsyncScope(); var stored = await verify.ServiceProvider.GetRequiredService<EnergoDbContext>().Set<RegionRow>().SingleAsync(r => r.Id == region.Id);
        Assert.Equal("Updated", stored.Name); Assert.Equal(2, stored.Version); Assert.True(stored.DirectorySequence > 0);
    }
    [PostgreSqlFact] public async Task Stale_version_rolls_back_row_audit_and_outbox()
    {
        var region = NewRegion(); await Create(region);
        await using var first = fixture.Services.CreateAsyncScope(); await using var second = fixture.Services.CreateAsyncScope();
        var a = (await first.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().FindAsync(region.Id))!;
        var b = (await second.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().FindAsync(region.Id))!;
        a.Rename("Winner", Context(a)); b.Rename("Stale", Context(b));
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        var error = await Assert.ThrowsAsync<DomainException>(() => second.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync()); Assert.Equal("versionConflict", error.Code);
        Assert.NotEmpty(b.Events);
        await using var verify = fixture.Services.CreateAsyncScope(); var db = verify.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.Equal("Winner", (await db.Set<RegionRow>().SingleAsync(r => r.Id == region.Id)).Name);
        Assert.Equal(2, await db.Set<AuditEntryRow>().CountAsync(audit => audit.EntityId == region.Id));
        var loserEventId = b.Events.Single().EventId; Assert.False(await db.OutboxMessages.AnyAsync(o => o.Id == loserEventId));
    }
    [PostgreSqlFact] public async Task Unique_constraint_failure_does_not_leave_created_audit_or_outbox()
    {
        var region = NewRegion(); await Create(region); var duplicate = new Region(Guid.NewGuid(), region.Code, "Duplicate");
        await using var scope = fixture.Services.CreateAsyncScope(); scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().Add(duplicate, Context(duplicate));
        await Assert.ThrowsAsync<DbUpdateException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync());
        await using var verify = fixture.Services.CreateAsyncScope(); var db = verify.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.False(await db.Set<RegionRow>().AnyAsync(r => r.Id == duplicate.Id)); Assert.False(await db.Set<AuditEntryRow>().AnyAsync(a => a.EntityId == duplicate.Id));
    }
    [PostgreSqlFact] public async Task Outer_transaction_rollback_includes_repository_changes()
    {
        var region = NewRegion();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>(); await using var transaction = await db.Database.BeginTransactionAsync();
            scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().Add(region, Context(region));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(); await transaction.RollbackAsync();
        }
        await using var verify = fixture.Services.CreateAsyncScope(); var check = verify.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.False(await check.Set<RegionRow>().AnyAsync(r => r.Id == region.Id)); Assert.False(await check.Set<AuditEntryRow>().AnyAsync(a => a.EntityId == region.Id));
    }
    [PostgreSqlFact] public async Task Jsonb_custom_values_preserve_decimal_and_null_after_restart_of_scope()
    {
        var field = Guid.NewGuid(); var schema = new EntitySchema(Guid.NewGuid(), Guid.NewGuid(), 1, "Synthetic", [new(field, "Number", FieldKind.Number, nullable: true)]);
        schema.Publish(Context(schema)); var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue> { [field] = new NumberValue(123.123456789012m) });
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IAggregateRepository<EntitySchema>>().Add(schema, new(Guid.NewGuid(), DateTimeOffset.UtcNow, 1, "Created"));
            scope.ServiceProvider.GetRequiredService<IAggregateRepository<CustomRecord>>().Add(record, Context(record));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var loaded = (await scope.ServiceProvider.GetRequiredService<IAggregateRepository<CustomRecord>>().FindAsync(record.Id))!;
            Assert.Equal(new NumberValue(123.123456789012m), loaded.Values[field]);
            loaded.Update(schema, new Dictionary<Guid, FieldValue> { [field] = new NullValue() }, Context(loaded)); await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        await using var verify = fixture.Services.CreateAsyncScope(); var final = (await verify.ServiceProvider.GetRequiredService<IAggregateRepository<CustomRecord>>().FindAsync(record.Id))!;
        Assert.Equal(2, final.Version); Assert.IsType<NullValue>(final.Values[field]);
    }
}
