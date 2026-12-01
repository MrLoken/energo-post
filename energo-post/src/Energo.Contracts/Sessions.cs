namespace Energo.Contracts;

public sealed record LoginRequest(string? Email, string? Password);
public sealed record SessionResponse(string AccessToken, DateTimeOffset ExpiresAt, string CsrfToken, SessionUserResponse User);
public sealed record SessionUserResponse(Guid Id, string Version, string DisplayName, string Email, string Kind, bool Active);

public sealed record AccessScopeResponse(string Kind, Guid? RegionId, IReadOnlyList<Guid> BranchIds);
public sealed record PermissionGrantResponse(string Permission, AccessScopeResponse Scope);
public sealed record MeResponse(SessionUserResponse User, IReadOnlyList<PermissionGrantResponse> Grants);

public sealed record UserCreateRequest(string? Email, string? DisplayName, string? InitialPassword, string? Kind);
public sealed record UserUpdateRequest(string? Email, string? DisplayName);
public sealed record UserArchiveRequest(string? Reason);
public sealed record UserResetPasswordRequest(string? NewPassword);

public sealed record RoleScopeRequest(string? Kind,
    [property: System.Text.Json.Serialization.JsonRequired] Guid? RegionId, Guid[]? BranchIds);
public sealed record RoleAssignmentCreateRequest(Guid UserId, string? Role, RoleScopeRequest? Scope);
public sealed record RoleAssignmentResponse(Guid Id, string Version, Guid UserId, string Role, AccessScopeResponse Scope,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
