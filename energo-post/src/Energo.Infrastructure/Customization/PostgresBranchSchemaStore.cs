using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
namespace Energo.Infrastructure.Customization;
internal sealed class PostgresBranchSchemaStore(EnergoDbContext db,AccessCommandTransaction commands):IBranchSchemaStore
{
    public async Task<BranchSchemaView[]> ListAsync(CancellationToken ct)
    {
        var rows=await db.Set<EntitySchemaRow>().AsNoTracking().Where(x=>x.TypeId==BranchSchemas.TypeId&&!x.Archived).OrderBy(x=>x.SchemaVersion).ToArrayAsync(ct);
        var ids=rows.Select(x=>x.Id).ToArray();
        var audit=await db.Set<AuditEntryRow>().AsNoTracking().Where(x=>ids.Contains(x.EntityId)&&x.EntityType=="EntitySchema").ToArrayAsync(ct);
        return rows.Select(row=>{var schema=StorageMapper.FromRow(row);var times=audit.Where(x=>x.EntityId==row.Id).Select(x=>x.OccurredAt).ToArray();
            return new BranchSchemaView(row.Id,row.Version,row.SchemaVersion,row.DisplayName,schema.State,schema.Fields.Values.ToArray(),times.Length==0?DateTimeOffset.UnixEpoch:times.Min(),times.Length==0?DateTimeOffset.UnixEpoch:times.Max());}).ToArray();
    }
    public Task<BranchSchemaView> ExecuteAsync(Guid actor,string operation,Guid? id,AccessCommandKey key,DateTimeOffset at,Func<Task> authorize,Func<Task<BranchSchemaView>> command,CancellationToken ct)=>
        commands.ExecuteAsync(actor,operation,id,key,at,operation.StartsWith("create",StringComparison.Ordinal)?201:200,authorize,command,ct);
}
