using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
namespace Energo.Application.Modules.Analytics;
/// <summary>Scoped live monthly view using the same domain calculation as the background worker.</summary>
public sealed class MonthlyOverview(ICalculationInputStore inputs,ICalculationRunStore runs,IBranchStore snapshots,
    ScopedRoleAccess access,IClock clock)
{
    public Task<CalculationAnalysis> ReadAsync(Guid[] branchIds,Guid[] resources,Guid? region,Period period,CancellationToken ct)=>snapshots.ReadSnapshotAsync(async()=>
    {
        if(period.To-period.From>TimeSpan.FromDays(32))throw new AccessCommandException("invalidMeteringData","The live overview is limited to one month.");
        var at=CalculationRuns.Timestamp(clock.UtcNow);
        var grants=await access.AuthorizeAsync("analytics.read",_=>true,ct);
        var targets=await CalculationRuns.RequireBranchesAsync(runs,branchIds,grants,at,ct);
        if(targets.Length>200)throw new AccessCommandException("invalidMeteringData","Filter the live overview to at most 200 branches.");
        var source=await inputs.ReadAsync(targets,grants,period,at,ct);
        var result=ConsumptionProjection.Calculate(source,targets,period,ct);
        var analysis=CalculationAnalysis.Build(new(Guid.NewGuid(),targets,period,null,at),source,result,at);
        return analysis with {Rows=analysis.Rows.Where(r=>(resources.Length==0||resources.Contains(r.ResourceId))&&(region is null||r.RegionId==region)).ToArray()};
    },ct);
}
