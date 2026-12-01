using System.Globalization;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Access;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Energo.Infrastructure.Identity;

internal sealed class PostgresUserAdministrationStore(EnergoDbContext db, UserManager<AppUser> users,
    IPasswordHasher<AppUser> hasher, AccessCommandTransaction commands) : IUserAdministrationStore
{
    public Task<bool> IsNetworkAdministratorAsync(Guid userId, CancellationToken cancellationToken) =>
        NetworkAdministrators().AnyAsync(id => id == userId, cancellationToken);

    public async Task<bool> IsLastNetworkAdministratorAsync(Guid userId, CancellationToken cancellationToken)
    {
        var administrators = await NetworkAdministrators().Distinct().Take(2).ToListAsync(cancellationToken);
        return administrators.Count == 1 && administrators[0] == userId;
    }

    private IQueryable<Guid> NetworkAdministrators()
    {
        var network = ((int)ScopeKind.Network).ToString(CultureInfo.InvariantCulture);
        var assignments = db.Set<RoleAssignmentRow>().FromSqlInterpolated(
            $"SELECT * FROM access.role_assignment WHERE \"Scope\"->>'Kind' = {network}");
        return from assignment in assignments
               join user in db.Users on assignment.UserId equals user.Id
               where !assignment.Archived && assignment.Role == (int)Role.Administrator && user.IsActive && !user.IsService
               select user.Id;
    }

    public async Task<ManagedUser?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return user is null ? null : Map(user);
    }

    public async Task<ManagedUser> CreateAsync(string email, string displayName, bool service, string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = Guid.NewGuid();
        var user = new AppUser
        {
            Id = id, Email = email, UserName = id.ToString("D"), DisplayName = displayName, IsService = service
        };
        EnsureSuccess(service ? await users.CreateAsync(user) : await users.CreateAsync(user, password));
        return Map(user);
    }

    public async Task<ManagedUser> UpdateAsync(ManagedUser updated, string? password, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleAsync(x => x.Id == updated.Id, cancellationToken);
        user.Email = updated.Email;
        user.DisplayName = updated.DisplayName;
        user.IsActive = updated.IsActive;
        user.Version = checked(user.Version + 1);
        if (password is not null)
            user.PasswordHash = hasher.HashPassword(user, password);
        if (password is not null || !user.IsActive)
            EnsureSuccess(await users.UpdateSecurityStampAsync(user));
        else
            EnsureSuccess(await users.UpdateAsync(user));
        return Map(user);
    }

    public Task<ManagedUser> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key,
        DateTimeOffset now, string reason, Func<Task<ManagedUser>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, target, key, now,
            operation switch { "createUser" => 201, "resetPassword" => 204, _ => 200 },
            async () =>
            {
                if (!await IsNetworkAdministratorAsync(actorId, cancellationToken))
                    throw new AccessCommandException("permissionDenied", "Network administrator access is required.");
            },
            () => ApplyAsync(actorId, operation, now, reason, command), cancellationToken);

    private async Task<ManagedUser> ApplyAsync(Guid actorId, string operation, DateTimeOffset now, string reason,
        Func<Task<ManagedUser>> command)
    {
        ManagedUser result;
        try
        {
            result = await command();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" })
        {
            throw new AccessCommandException("invalidState", "The email is already registered.");
        }

        var eventId = Guid.NewGuid();
        db.Set<AuditEntryRow>().Add(new()
        {
            Id = eventId, ActorId = actorId, OccurredAt = now, EntityType = "User", EntityId = result.Id,
            Version = result.Version, Action = operation, Reason = reason
        });
        db.OutboxMessages.Add(new()
        {
            Id = eventId, OccurredAt = now, Type = operation + ".v1",
            Payload = JsonSerializer.Serialize(new { eventId, occurredAt = now, userId = result.Id, result.Version, actorId })
        });
        return result;
    }

    private static ManagedUser Map(AppUser user) =>
        new(user.Id, user.Version, user.DisplayName, user.Email!, user.IsService, user.IsActive);

    private static void EnsureSuccess(IdentityResult result)
    {
        if (result.Succeeded) return;
        if (result.Errors.Any(x => x.Code is "DuplicateEmail" or "DuplicateUserName"))
            throw new AccessCommandException("invalidState", "The email is already registered.");
        if (result.Errors.Any(x => x.Code == "ConcurrencyFailure"))
            throw new AccessCommandException("invalidState", "The account changed during the command.");
        throw new AccessCommandException("invalidUserData", "The account data is invalid.");
    }
}
