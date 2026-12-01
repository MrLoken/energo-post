using System.Text.Json;
namespace Energo.Contracts;
public sealed record ExtensionFieldRequest(Guid Id,string? Code,string? Label,string? Kind,bool Required,bool Nullable,bool Editable,bool Computed,bool Filterable,Guid? UnitId,string? Min,string? Max,int? MaxLength,JsonElement? DefaultValue,Guid? TargetEntityTypeId);
public sealed record EntityTypeRequest(string? Code,string? Name,string? ScopeKind,ExtensionFieldRequest[]? Fields,Guid? WorkflowDefinitionId);
public sealed record DefinitionVersionRequest(Guid? BaseVersionId,string? Name,ExtensionFieldRequest[]? Fields,Guid? WorkflowDefinitionId);
