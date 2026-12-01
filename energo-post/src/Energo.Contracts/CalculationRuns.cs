namespace Energo.Contracts;

public sealed record CalculationStartRequest(Guid[]? BranchIds, VolumePeriodRequest? Period, string? Reason);
public sealed record CalculationJobProblem(string Type, string Title, int Status, string Code, string TraceId);
public sealed record CalculationJobResponse(Guid Id, string Version, string Kind, string State, int Progress, bool Cancellable,
    Guid? ResultFileId, Guid? ResultResourceId, string? ResultType, CalculationJobProblem? Error,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);
