namespace Energo.Contracts;

public sealed record IntegrationTokenRequest(Guid SubjectId, string[]? Permissions, RoleScopeRequest? Scope,
    string? ExpiresAt, string? Name);
public sealed record IntegrationTokenIssuedResponse(Guid Id, string Token, DateTimeOffset ExpiresAt);
