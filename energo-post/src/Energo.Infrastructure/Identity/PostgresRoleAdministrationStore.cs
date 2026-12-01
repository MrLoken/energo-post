using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Access;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Identity;

internal sealed class PostgresRoleAdministrationStore(EnergoDbContext db, AccessCommandTransaction commands)
    : IRoleAdministrationStore
{
    public async Task<IReadOnlyList<AccessScope>> AdministratorScopesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var assignments = await ActiveAdministrators().Where(x => x.UserId == userId).ToListAsync(cancellationToken);
        return assignments.Select(x => StorageMapper.FromRow(x).Scope).ToArray();
    }

    public Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(x => x.Id == userId && x.IsActive, cancellationToken);

    public Task<bool> IsActiveRegionAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<RegionRow>().AnyAsync(x => x.Id == id && !x.Archived, cancellationToken);

    public async Task<IReadOnlyList<ObjectLocation>> LocateBranchesAsync(Guid[] ids, DateTimeOffset at, bool requireActive,
        CancellationToken cancellationToken)
    {
        var rows = await db.Set<BranchRow>().AsNoTracking().Where(x => ids.Contains(x.Id) && (!requireActive || !x.Archived))
            .Select(x => new { x.Id, x.Parameters }).ToListAsync(cancellationToken);
        var locations = new List<ObjectLocation>(rows.Count);
        foreach (var row in rows)
        {
            var current = row.Parameters.Entries.SingleOrDefault(x => x.Period.From <= at && (x.Period.To == null || at < x.Period.To));
            if (current is not null) locations.Add(new(row.Id, current.Value.RegionId));
        }
        return locations;
    }

    public async Task<(DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)> TimestampsAsync(Guid assignmentId, long version,
        CancellationToken cancellationToken)
    {
        var history = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(RoleAssignment) && x.EntityId == assignmentId && x.Version <= version)
            .GroupBy(x => x.EntityId)
            .Select(group => new { Created = group.Min(x => x.OccurredAt), Updated = group.Max(x => x.OccurredAt) })
            .SingleAsync(cancellationToken);
        return (history.Created, history.Updated);
    }

    public async Task<bool> IsLastNetworkAdministratorAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var network = (int)ScopeKind.Network;
        var assignments = db.Set<RoleAssignmentRow>().FromSqlInterpolated(
            $"SELECT * FROM access.role_assignment WHERE (\"Scope\"->>'Kind')::integer = {network}");
        var active = from assignment in assignments
                     join administrator in ActiveAdministrators() on assignment.Id equals administrator.Id
                     select assignment.Id;
        var ids = await active.Take(2).ToListAsync(cancellationToken);
        return ids.Count == 1 && ids[0] == assignmentId;
    }

    public Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var stamp = Guid.NewGuid().ToString("N");
        var concurrency = Guid.NewGuid().ToString("D");
        return db.Users.Where(x => x.Id == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.SecurityStamp, stamp)
                .SetProperty(x => x.ConcurrencyStamp, concurrency), cancellationToken);
    }

    public Task<ManagedRoleAssignment> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key,
        DateTimeOffset now, Func<Task> authorize, Func<Task<ManagedRoleAssignment>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, target, key, now, operation == "createRoleAssignment" ? 201 : 200,
            authorize, command, cancellationToken);

    private IQueryable<RoleAssignmentRow> ActiveAdministrators() =>
        from assignment in db.Set<RoleAssignmentRow>().AsNoTracking()
        join user in db.Users on assignment.UserId equals user.Id
        where user.IsActive && !user.IsService && !assignment.Archived && assignment.Role == (int)Role.Administrator
        select assignment;
}
