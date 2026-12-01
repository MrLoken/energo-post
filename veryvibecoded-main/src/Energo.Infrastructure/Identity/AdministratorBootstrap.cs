using Energo.Application.Abstractions;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Identity;

public sealed class AdministratorBootstrap(
    EnergoDbContext db,
    UserManager<AppUser> users,
    IAggregateRepository<RoleAssignment> assignments,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task EnsureFirstUserAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        if (password.Length is < 12 or > 128)
            throw new InvalidOperationException("The bootstrap password must have 12–128 characters.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AccessCommandTransaction.LockAdministrationAsync(db, cancellationToken);
        if (await db.Users.AnyAsync(cancellationToken)) return;

        var user = new AppUser { Id = Guid.NewGuid(), Email = email, UserName = email, DisplayName = "Administrator" };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
            throw new InvalidOperationException("Bootstrap administrator rejected: " +
                string.Join(", ", created.Errors.Select(error => error.Code)));

        var assignment = new RoleAssignment(Guid.NewGuid(), user.Id, Role.Administrator, AccessScope.Network());
        assignments.Add(assignment, new(user.Id, clock.UtcNow, 1, "Configured initial administrator"));
        await unitOfWork.CommitAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
