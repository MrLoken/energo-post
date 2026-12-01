using Microsoft.AspNetCore.Identity;
namespace Energo.Persistence.Identity;
public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public bool IsService { get; set; }
    public long DirectorySequence { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Version { get; set; } = 1;
    public bool IsActive { get; set; } = true;
}
