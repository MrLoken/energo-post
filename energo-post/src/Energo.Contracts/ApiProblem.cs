namespace Energo.Contracts;
public sealed record FieldError(string Path, string Code, string Message, int? Row = null);
public sealed record ApiProblem(string Type, string Title, int Status, string Code, string TraceId, string? Detail = null, IReadOnlyList<FieldError>? Errors = null, string? CurrentVersion = null);
