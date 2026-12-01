namespace Energo.Contracts;

public sealed record CapabilityResponse(string Code, bool Enabled, bool Available, string? Reason, string? Provider);
