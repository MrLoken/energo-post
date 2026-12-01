using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
namespace Energo.Domain.Modules.Automation;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record ScriptDefinitionSnapshot(Guid Id, long Version, bool Archived,
    string Code,
    string Hash,
    string LanguageVersion,
    string HostApiVersion,
    ScriptState State,
    IReadOnlyList<ScriptEntryPoint> EntryPoints,
    IReadOnlyList<Guid> QueryIds);

public sealed partial class ScriptDefinition
{
    public ScriptDefinitionSnapshot CaptureState() => new(Id, Version, Archived,
        Code,
        Hash,
        LanguageVersion,
        HostApiVersion,
        State,
        Rules.Snapshot(EntryPoints),
        Rules.Snapshot(QueryIds));
    public static ScriptDefinition Restore(ScriptDefinitionSnapshot state) => new(state);
    private ScriptDefinition(ScriptDefinitionSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Code = state.Code;
        Hash = state.Hash;
        LanguageVersion = state.LanguageVersion;
        HostApiVersion = state.HostApiVersion;
        State = state.State;
        EntryPoints = Rules.Snapshot(state.EntryPoints);
        QueryIds = Rules.Snapshot(state.QueryIds);
    }
}
