using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;

namespace Energo.Application.Modules.Customization;

public sealed record BranchSchemaView(Guid Id, long Version, int Number, string Name, DefinitionState State,
    FieldDefinition[] Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public interface IBranchSchemaStore
{
    Task<BranchSchemaView[]> ListAsync(CancellationToken cancellationToken);
    Task<BranchSchemaView> ExecuteAsync(Guid actor, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<BranchSchemaView>> command, CancellationToken cancellationToken);
}
/// <summary>Версионируемые дополнительные параметры существующей карточки отделения.</summary>
public sealed class BranchSchemas(IBranchSchemaStore store, IAggregateRepository<EntitySchema> repository,
    CustomizationAccess access, IUnitOfWork unitOfWork)
{
    public static readonly Guid TypeId = Guid.Parse("24ef3940-7356-5e57-a289-6461108d1d03");
    public async Task<BranchSchemaView[]> ListAsync(CancellationToken ct)
    { await access.AuthorizeAsync(false, ct); return await store.ListAsync(ct); }
    public async Task<BranchSchemaView> GetAsync(Guid id, CancellationToken ct) =>
        (await ListAsync(ct)).SingleOrDefault(x => x.Id == id) ?? throw Missing();
    public Task<BranchSchemaView> CreateAsync(string name, FieldDefinition[] fields, long? expected,
        AccessCommandKey key, CancellationToken ct) => ExecuteAsync(expected is null?"createEntityType":"createEntityTypeVersion", null, key, async at =>
        {
            var prior = await store.ListAsync(ct);
            if (prior.Length == 0 ? expected is not null : expected != prior.Sum(x => x.Version))
                throw new AccessCommandException("versionConflict", "The field definitions have changed.", prior.Length == 0 ? 1 : prior.Sum(x => x.Version));
            if(prior.Length>=200)throw new AccessCommandException("invalidState","At most 200 schema versions are supported.");
            if(fields.Length>200)throw new AccessCommandException("invalidFieldValue", "At most 200 fields are supported.");
            var published=prior.Where(x=>x.State==DefinitionState.Published).OrderByDescending(x=>x.Number).FirstOrDefault();
            // Existing records stay valid: published fields cannot be removed, retyped or made newly required.
            if(published is not null && published.Fields.Any(old=>!fields.Any(f=>f.Id==old.Id&&f==old)))
                throw new AccessCommandException("invalidFieldValue", "Existing fields are immutable; add a new optional field.");
            if(fields.Any(f=>f.Required||f.Computed||!f.Editable||f.Kind==FieldKind.Reference))
                throw new AccessCommandException("invalidFieldValue", "Branch extensions support optional editable text, number, date and boolean fields.");
            var schema=new EntitySchema(Guid.NewGuid(),TypeId,prior.Length==0?1:prior.Max(x=>x.Number)+1,name,fields);
            repository.Add(schema,new(access.ActorId(),at,1,"Branch extension draft created"));
            await unitOfWork.CommitAsync(ct);
            return (await store.ListAsync(ct)).Single(x=>x.Id==schema.Id);
        },ct);
    public Task<BranchSchemaView> PublishAsync(Guid id,long version,string reason,AccessCommandKey key,CancellationToken ct) =>
        ExecuteAsync("publishEntityTypeVersion",id,key,async at=>
        {
            var schema=await repository.FindAsync(id,ct)??throw Missing();
            if(schema.TypeId!=TypeId)throw Missing();
            if(schema.Version!=version)throw new AccessCommandException("versionConflict","Schema version changed.",schema.Version);
            if(schema.State!=DefinitionState.Draft)throw new AccessCommandException("invalidState","Only a draft can be published.");
            var all=await store.ListAsync(ct);
            if(all.Any(x=>x.Number>schema.SchemaVersion&&x.State==DefinitionState.Published))throw new AccessCommandException("invalidState","A newer schema is already published.");
            var latest=all.Where(x=>x.State==DefinitionState.Published).OrderByDescending(x=>x.Number).FirstOrDefault();
            if(latest is not null&&latest.Fields.Any(old=>!schema.Fields.Values.Any(f=>f==old)))throw new AccessCommandException("invalidFieldValue","The draft would remove or change a published field.");
            schema.Publish(new(access.ActorId(),at,version,reason));await unitOfWork.CommitAsync(ct);
            return (await store.ListAsync(ct)).Single(x=>x.Id==id);
        },ct);
    private Task<BranchSchemaView> ExecuteAsync(string operation,Guid? id,AccessCommandKey key,
        Func<DateTimeOffset,Task<BranchSchemaView>> command,CancellationToken ct)
    {
        var at=access.ReadTime();return store.ExecuteAsync(access.ActorId(),operation,id,key,at,
            async()=>{await access.AuthorizeAsync(true,ct);},()=>command(at),ct);
    }
    private static AccessCommandException Missing()=>new("resourceNotFound","Branch schema not found.");
}
