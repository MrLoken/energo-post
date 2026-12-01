namespace Energo.ScriptProtocol;
/// <summary>Transport assembly: never reference Domain, EF, ASP.NET or host services here.</summary>
public sealed record RunnerInfo(string Language, string HostApiVersion, bool ExecutionEnabled);
