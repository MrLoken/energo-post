using System.Text.Json;
using Energo.Domain.Common;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace Energo.Infrastructure.Repositories;

/// <summary>Maps domain changes to tracked rows, audit and outbox in one SaveChanges transaction.</summary>
internal sealed class PersistenceSession(EnergoDbContext db)
{
    private readonly Dictionary<(Type, Guid), Entry> _entries = [];
    private bool _finished;
    internal void EnsureUsable() { if (_finished) throw new InvalidOperationException("Unit of work is completed or failed; create a new scope."); }
    internal T? Find<T>(Guid id) where T : AggregateRoot => _entries.TryGetValue((typeof(T), id), out var entry) ? (T)entry.Aggregate : null;
    internal void Track<T, TRow>(T aggregate, TRow row, IRowMapper<T, TRow> mapper, ChangeContext? creation) where T : AggregateRoot where TRow : StorageRow
    {
        EnsureUsable();
        _entries.Add((typeof(T), aggregate.Id), new(aggregate, creation, () => db.Entry(row).CurrentValues.SetValues(mapper.ToRow(aggregate))));
    }
    internal async Task CommitAsync(CancellationToken cancellationToken)
    {
        EnsureUsable();
        try
        {
            foreach (var entry in _entries.Values)
            {
                entry.Synchronize();
                if (entry.Creation is { } creation)
                {
                    var action = entry.Aggregate switch
                    {
                        Energo.Domain.Modules.Exchange.BackgroundJob job when db.Set<CalculationRunRow>().Local.Any(x => x.Id == job.Id)
                            => "calculationRequested",
                        Energo.Domain.Modules.Calculation.AllocationRule { SupersedesId: not null, Published: false } => "allocationCorrectionDrafted",
                        Energo.Domain.Modules.Calculation.AllocationRule { SupersedesId: not null, Published: true } => "allocationCarriedForward",
                        _ => "created"
                    };
                    Stage(new(Guid.NewGuid(), creation.At, entry.Aggregate.Id, entry.Aggregate.GetType().Name, 1, creation.ActorId, action, creation.Reason));
                }
                foreach (var domainEvent in entry.Aggregate.Events)
                {
                    if (domainEvent is not AggregateChanged changed) throw new InvalidOperationException("Unsupported domain event mapper.");
                    Stage(changed);
                }
            }
            await SynchronizeRegisters(cancellationToken);
            await SynchronizeReadingRevisions(cancellationToken);
            await SynchronizeVolumeRevisions(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            foreach (var entry in _entries.Values) entry.Aggregate.ClearEvents();
        }
        catch (DbUpdateConcurrencyException ex) { throw new DomainException("versionConflict", $"Concurrent update detected ({ex.Entries.Count} affected rows)."); }
        catch (Exception exception) when (TranslateConflict(exception) is { } conflict)
        {
            throw conflict;
        }
        finally { _finished = true; }
    }

    private static DomainException? TranslateConflict(Exception exception)
    {
        // PostgreSQL can reject the write during SaveChanges or at transaction commit.
        var error = exception as PostgresException
            ?? (exception as DbUpdateException)?.InnerException as PostgresException;
        return (error?.SqlState, error?.ConstraintName) switch
        {
            (PostgresErrorCodes.ExclusionViolation, "ex_installation_meter_period" or "ex_installation_point_period")
                => new("overlappingPeriod", "The meter or metering point already has an installation in this period."),
            (PostgresErrorCodes.ExclusionViolation, "ex_tariff_assignment_point_zone_period")
                => new("overlappingPeriod", "A tariff assignment for this point and zone already covers part of this period."),
            (PostgresErrorCodes.ExclusionViolation, "ex_allocation_rule_point_period")
                => new("overlappingPeriod", "A published allocation rule for this point already covers part of this period."),
            (PostgresErrorCodes.ExclusionViolation, "ex_period_volume_accepted_range")
                => new("overlappingPeriod", "An accepted direct volume overlaps this interval for the same tariff zone."),
            (PostgresErrorCodes.UniqueViolation, "PK_installed_register")
                => new("registerAlreadyInstalled", "Register identities cannot be reused."),
            (PostgresErrorCodes.UniqueViolation, "IX_reading_RegisterId_AcceptedAt")
                => new("duplicateObservation", "This register already has an accepted observation at the same instant."),
            _ => null
        };
    }
    private void Stage(AggregateChanged change)
    {
        var payload = new ChangePayload(change.EventId, change.OccurredAt, change.AggregateId, change.AggregateType, change.Version, change.ActorId, change.Action, change.Reason);
        var type = (change.AggregateType, change.Action) switch
        {
            (nameof(Energo.Domain.Modules.Access.RoleAssignment), "created") => "createRoleAssignment.v1",
            (nameof(Energo.Domain.Modules.Access.RoleAssignment), "archived") => "archiveRoleAssignment.v1",
            (nameof(Energo.Domain.Modules.Analytics.AnomalyRule), "created") => "createAnomalyRule.v1",
            (nameof(Energo.Domain.Modules.Analytics.AnomalyRule), "anomalyRuleUpdated") => "updateAnomalyRule.v1",
            (nameof(Energo.Domain.Modules.Analytics.AnomalyRule), "archived") => "archiveAnomalyRule.v1",
            (nameof(Energo.Domain.Modules.Analytics.Anomaly), "anomalyAcknowledged") => "acknowledgeAnomaly.v1",
            (nameof(Energo.Domain.Modules.Analytics.Anomaly), "anomalyResolved") => "resolveAnomaly.v1",
            (nameof(Energo.Domain.Modules.Registry.Region), "created") => "createRegion.v1",
            (nameof(Energo.Domain.Modules.Registry.Region), "regionRenamed") => "updateRegion.v1",
            (nameof(Energo.Domain.Modules.Registry.Region), "archived") => "archiveRegion.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogDefinition), "created") => "createCatalog.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogDefinition), "catalogRenamed") => "updateCatalog.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogDefinition), "archived") => "archiveCatalog.v1",
            (nameof(Energo.Domain.Modules.Customization.UnitDefinition), "created") => "createUnit.v1",
            (nameof(Energo.Domain.Modules.Customization.UnitDefinition), "archived") => "archiveUnit.v1",
            (nameof(Energo.Domain.Modules.Customization.ResourceDefinition), "created") => "createResource.v1",
            (nameof(Energo.Domain.Modules.Customization.ResourceDefinition), "archived") => "archiveResource.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogItem), "created") => "createCatalogEntry.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogItem), "catalogItemRenamed") => "updateCatalogEntry.v1",
            (nameof(Energo.Domain.Modules.Customization.CatalogItem), "archived") => "archiveCatalogEntry.v1",
            (nameof(Energo.Domain.Modules.Registry.Branch), "created") => "createBranch.v1",
            (nameof(Energo.Domain.Modules.Registry.Branch), "branchUpdated") => "updateBranch.v1",
            (nameof(Energo.Domain.Modules.Registry.Branch), "branchHistoryCorrected") => "addBranchHistory.v1",
            (nameof(Energo.Domain.Modules.Registry.Branch), "archived") => "archiveBranch.v1",
            (nameof(Energo.Domain.Modules.Registry.Space), "created") => "createSpace.v1",
            (nameof(Energo.Domain.Modules.Registry.Space), "spaceUpdated") => "updateSpace.v1",
            (nameof(Energo.Domain.Modules.Registry.Space), "spaceAreaChanged") => "addSpaceHistory.v1",
            (nameof(Energo.Domain.Modules.Registry.Space), "archived") => "archiveSpace.v1",
            (nameof(Energo.Domain.Modules.Maintenance.Notification), "notificationRead") => "markNotificationRead.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "created") => "createWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workStarted") => "startWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workSubmitted") => "submitWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workAccepted") => "acceptWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workReturned") => "returnWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workCancelled") => "cancelWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workAssigned") => "assignWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "workRescheduled") => "rescheduleWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Maintenance.WorkOrder), "archived") => "archiveWorkOrder.v1",
            (nameof(Energo.Domain.Modules.Registry.Equipment), "created") => "createEquipment.v1",
            (nameof(Energo.Domain.Modules.Registry.Equipment), "equipmentUpdated") => "updateEquipment.v1",
            (nameof(Energo.Domain.Modules.Registry.Equipment), "archived") => "archiveEquipment.v1",
            (nameof(Energo.Domain.Modules.Registry.Attendance), "created") => "createOccupancy.v1",
            (nameof(Energo.Domain.Modules.Registry.Attendance), "occupancyCorrected") => "correctOccupancy.v1",
            (nameof(Energo.Domain.Modules.Metering.MeteringPoint), "created") => "createMeteringPoint.v1",
            (nameof(Energo.Domain.Modules.Metering.MeteringPoint), "primarySourceChanged") => "createSourceRule.v1",
            (nameof(Energo.Domain.Modules.Metering.MeteringPoint), "archived") => "archiveMeteringPoint.v1",
            (nameof(Energo.Domain.Modules.Metering.Meter), "created") => "createMeter.v1",
            (nameof(Energo.Domain.Modules.Metering.Meter), "meterVerified") => "createVerification.v1",
            (nameof(Energo.Domain.Modules.Metering.Meter), "archived") => "archiveMeter.v1",
            (nameof(Energo.Domain.Modules.Metering.Installation), "created") => "createInstallation.v1",
            (nameof(Energo.Domain.Modules.Metering.Installation), "meterRemoved") => "removeInstallation.v1",
            (nameof(Energo.Domain.Modules.Metering.Installation), "meterReplaced") => "replaceInstallation.v1",
            (nameof(Energo.Domain.Modules.Metering.Installation), "registerEventRecorded") => "recordRegisterEvent.v1",
            (nameof(Energo.Domain.Modules.Metering.Installation), "coefficientChanged") => "changeCoefficient.v1",
            (nameof(Energo.Domain.Modules.Metering.Reading), "created") => "createReading.v1",
            (nameof(Energo.Domain.Modules.Metering.Reading), "readingCorrected") => "correctReading.v1",
            (nameof(Energo.Domain.Modules.Metering.Reading), "readingConfirmed" or "readingRejected") => "decideReading.v1",
            (nameof(Energo.Domain.Modules.Metering.PeriodObservation), "created") => "createPeriodVolume.v1",
            (nameof(Energo.Domain.Modules.Metering.PeriodObservation), "periodObservationCorrected") => "correctPeriodVolume.v1",
            (nameof(Energo.Domain.Modules.Metering.PeriodObservation), "periodObservationConfirmed" or "periodObservationRejected") => "decidePeriodVolume.v1",
            (nameof(Energo.Domain.Modules.Calculation.Tariff), "created") => "createTariff.v1",
            (nameof(Energo.Domain.Modules.Calculation.Tariff), "archived") => "archiveTariff.v1",
            (nameof(Energo.Domain.Modules.Calculation.TariffAssignmentRevision), "created") => "createTariffAssignment.v1",
            (nameof(Energo.Domain.Modules.Calculation.TariffAssignmentRevision), "archived") => "archiveTariffAssignment.v1",
            (nameof(Energo.Domain.Modules.Calculation.TariffAssignmentRevision), "tariffAssignmentCorrected") => "correctTariffAssignment.v1",
            (nameof(Energo.Domain.Modules.Calculation.AllocationRule), "created") => "createAllocationRule.v1",
            (nameof(Energo.Domain.Modules.Calculation.AllocationRule), "allocationPublished") => "publishAllocationRule.v1",
            (nameof(Energo.Domain.Modules.Calculation.AllocationRule), "allocationCorrectionDrafted") => "correctAllocationRule.v1",
            (nameof(Energo.Domain.Modules.Calculation.AllocationRule), "archived") => "archiveAllocationRule.v1",
            (nameof(Energo.Domain.Modules.Exchange.BackgroundJob), "calculationRequested") => Energo.Application.Modules.Calculation.CalculationRuns.StartedEvent,
            _ => "aggregate.changed.v1"
        };
        db.OutboxMessages.Add(new() { Id = change.EventId, OccurredAt = change.OccurredAt, Type = type, Payload = JsonSerializer.Serialize(payload) });
        db.Set<AuditEntryRow>().Add(new() { Id = change.EventId, ActorId = change.ActorId, OccurredAt = change.OccurredAt, EntityId = change.AggregateId, EntityType = change.AggregateType, Version = change.Version, Action = change.Action, Reason = change.Reason });
    }
    private async Task SynchronizeRegisters(CancellationToken cancellationToken)
    {
        foreach (var entry in db.ChangeTracker.Entries<InstallationRow>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToArray())
        {
            var row = entry.Entity;
            var existing = entry.State == EntityState.Added ? [] : await db.Set<InstalledRegisterRow>().Where(r => r.InstallationId == row.Id).Select(r => r.Id).ToListAsync(cancellationToken);
            if (existing.Except(row.InitialValues.Keys).Any()) throw new InvalidOperationException("Installed register identities cannot be removed.");
            foreach (var id in row.InitialValues.Keys.Except(existing)) db.Set<InstalledRegisterRow>().Add(new() { Id = id, InstallationId = row.Id });
        }
    }
    private async Task SynchronizeReadingRevisions(CancellationToken cancellationToken)
    {
        foreach (var entry in db.ChangeTracker.Entries<ReadingRow>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToArray())
        {
            var row = entry.Entity;
            var existing = entry.State == EntityState.Added ? [] : await db.Set<ReadingRevisionRow>()
                .Where(r => r.ReadingId == row.Id).Select(r => r.Number).ToListAsync(cancellationToken);
            foreach (var revision in row.Revisions.Where(x => !existing.Contains(x.Number)))
                db.Set<ReadingRevisionRow>().Add(new() { Id = revision.Id!.Value, ReadingId = row.Id, Number = revision.Number });
        }
    }

    private async Task SynchronizeVolumeRevisions(CancellationToken cancellationToken)
    {
        foreach (var entry in db.ChangeTracker.Entries<PeriodObservationRow>()
            .Where(e => e.Entity.Kind == 0 && e.State is EntityState.Added or EntityState.Modified).ToArray())
        {
            var row = entry.Entity;
            var existing = entry.State == EntityState.Added ? [] : await db.Set<PeriodVolumeRevisionRow>()
                .Where(r => r.ObservationId == row.Id).Select(r => r.Number).ToListAsync(cancellationToken);
            foreach (var revision in row.Revisions.Where(x => !existing.Contains(x.Number)))
                db.Set<PeriodVolumeRevisionRow>().Add(new() { Id = revision.Id!.Value, ObservationId = row.Id, Number = revision.Number });
        }
    }

    private sealed record Entry(AggregateRoot Aggregate, ChangeContext? Creation, Action Synchronize);
    private sealed record ChangePayload(Guid EventId, DateTimeOffset OccurredAt, Guid AggregateId, string AggregateType, long Version, Guid ActorId, string Action, string Reason);
}
