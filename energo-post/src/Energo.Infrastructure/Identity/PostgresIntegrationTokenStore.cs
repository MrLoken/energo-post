using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Identity;

internal sealed class PostgresIntegrationTokenStore(EnergoDbContext db, AccessCommandTransaction commands) : IIntegrationTokenStore
{
    public async Task<IntegrationToken?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Set<IntegrationTokenRow>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : Map(row);
    }

    public async Task<IntegrationToken?> FindByHashAsync(byte[] hash, CancellationToken cancellationToken)
    {
        var row = await db.Set<IntegrationTokenRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        return row is null ? null : Map(row);
    }

    public Task<bool> IsActiveAsync(Guid userId, bool service, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(x => x.Id == userId && x.IsActive && x.IsService == service, cancellationToken);

    public Task AddAsync(IntegrationToken token, byte[] hash, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        db.Set<IntegrationTokenRow>().Add(new()
        {
            Id = token.Id, SubjectId = token.SubjectId, IssuerId = token.IssuerId, Name = token.Name,
            Scope = StorageMapper.ToData(token.Scope), TokenHash = hash, Permissions = token.Permissions,
            IssuedAt = token.IssuedAt, ExpiresAt = token.ExpiresAt
        });
        Stage(token, token.IssuerId, token.IssuedAt, 1, "issueIntegrationToken", "Integration token issued");
        return Task.CompletedTask;
    }

    public async Task RevokeAsync(IntegrationToken token, Guid actorId, DateTimeOffset now, string reason, CancellationToken cancellationToken)
    {
        var row = await db.Set<IntegrationTokenRow>().SingleAsync(x => x.Id == token.Id, cancellationToken);
        row.RevokedAt = now;
        Stage(token, actorId, now, 2, "revokeIntegrationToken", reason);
    }

    public Task<IssuedIntegrationToken> ExecuteIssueAsync(Guid actorId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<IssuedIntegrationToken>> issue, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, "issueIntegrationToken", null, key, now, 201, authorize, issue, cancellationToken,
            oneTimeReceipt: result => JsonSerializer.Serialize(new { result.Id, result.ExpiresAt }));

    public Task ExecuteRevokeAsync(Guid actorId, Guid id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task> revoke, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, "revokeIntegrationToken", id, key, now, 204, authorize, async () =>
        {
            await revoke();
            return true;
        }, cancellationToken);

    private void Stage(IntegrationToken token, Guid actorId, DateTimeOffset at, long version, string operation, string reason)
    {
        var eventId = Guid.NewGuid();
        db.Set<AuditEntryRow>().Add(new()
        {
            Id = eventId, ActorId = actorId, OccurredAt = at, EntityType = "IntegrationToken", EntityId = token.Id,
            Version = version, Action = operation, Reason = reason
        });
        db.OutboxMessages.Add(new()
        {
            Id = eventId, OccurredAt = at, Type = operation + ".v1",
            Payload = JsonSerializer.Serialize(new { eventId, occurredAt = at, tokenId = token.Id, token.SubjectId, actorId, version })
        });
    }

    private static IntegrationToken Map(IntegrationTokenRow row) =>
        new(row.Id, row.SubjectId, row.IssuerId, row.Name, row.Permissions, StorageMapper.FromData(row.Scope), row.IssuedAt, row.ExpiresAt, row.RevokedAt);
}
