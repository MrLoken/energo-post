using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Metering;

public sealed class MeteringAccess(ScopedRoleAccess access)
{
    internal Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "metering.write" : "metering.read",
            role => !write || role is Role.Operations or Role.Administrator, cancellationToken);

    internal Task<BranchSecurity> AuthorizeAsync(string permission, Func<Role, bool> allowed,
        CancellationToken cancellationToken, bool required = true) =>
        access.AuthorizeAsync(permission, allowed, cancellationToken, required);
}
