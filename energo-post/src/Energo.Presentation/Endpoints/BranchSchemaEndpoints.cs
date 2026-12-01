using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Contracts;
using Energo.Domain.Modules.Customization;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
namespace Energo.Presentation.Endpoints;
public static class BranchSchemaEndpoints
{
    public static void MapBranchSchemaEndpoints(this IEndpointRouteBuilder routes)
    {
        var g=routes.MapGroup("/api/v1").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication());
        g.MapGet("/entity-types",async(HttpContext h,BranchSchemas s)=>{ValidateList(h);var all=await s.ListAsync(h.RequestAborted);return AccessDirectoryHttp.Reply(h,all.Length==0?Array.Empty<object>():[Type(all)],null);}).WithName("listEntityTypes");
        g.MapGet("/entity-types/{id}",async(HttpContext h,string id,BranchSchemas s)=>{TypeId(id);var all=await s.ListAsync(h.RequestAborted);if(all.Length==0)throw Missing();return Results.Ok(Type(all));}).WithName("getEntityType");
        g.MapPost("/entity-types",async(HttpContext h,BranchSchemas s,AccessCommandFingerprint f)=>{
            var r=await BodyAsync<EntityTypeRequest>(h);if(r.Code!="branch"||r.ScopeKind!="branch"||r.WorkflowDefinitionId is not null)throw new AccessCommandException("invalidFieldValue","This endpoint supports the built-in branch extension only.");
            var v=await s.CreateAsync(Name(r.Name),Fields(r.Fields),null,CommandKey(h,r,f),h.RequestAborted);return Results.Created($"/api/v1/entity-types/{BranchSchemas.TypeId}",Type([v]));
        }).WithName("createEntityType");
        g.MapGet("/entity-types/{id}/versions",async(HttpContext h,string id,BranchSchemas s)=>{TypeId(id);ValidateList(h);var all=await s.ListAsync(h.RequestAborted);return AccessDirectoryHttp.Reply(h,all.Select(v=>Version(v,all)).ToArray(),null);}).WithName("listEntityTypeVersions");
        g.MapPost("/entity-types/{id}/versions",async(HttpContext h,string id,BranchSchemas s,AccessCommandFingerprint f)=>{
            TypeId(id);var r=await BodyAsync<DefinitionVersionRequest>(h);if(r.WorkflowDefinitionId is not null)throw InvalidRequest();var all=await s.ListAsync(h.RequestAborted);
            if(r.BaseVersionId is not null&&!all.Any(v=>v.Id==r.BaseVersionId))throw Missing();
            var v=await s.CreateAsync(Name(r.Name),Fields(r.Fields),ExpectedVersion(h),CommandKey(h,r,f),h.RequestAborted);h.Response.Headers.ETag=ETag(v.Version);return Results.Created($"/api/v1/entity-type-versions/{v.Id}",Version(v,[..all,v]));
        }).WithName("createEntityTypeVersion");
        g.MapGet("/entity-type-versions/{id}",async(HttpContext h,string id,BranchSchemas s)=>{var all=await s.ListAsync(h.RequestAborted);var v=all.SingleOrDefault(x=>x.Id==ResourceId(id))??throw Missing();h.Response.Headers.ETag=ETag(v.Version);return Results.Ok(Version(v,all));}).WithName("getEntityTypeVersion");
        g.MapPost("/entity-type-versions/{id}/publish",async(HttpContext h,string id,BranchSchemas s,AccessCommandFingerprint f)=>{var r=await BodyAsync<UserArchiveRequest>(h);var v=await s.PublishAsync(ResourceId(id),ExpectedVersion(h),Name(r.Reason),CommandKey(h,r,f),h.RequestAborted);h.Response.Headers.ETag=ETag(v.Version);return Results.Ok(Version(v,await s.ListAsync(h.RequestAborted)));}).WithName("publishEntityTypeVersion");
    }
    private static void TypeId(string id){if(ResourceId(id)!=BranchSchemas.TypeId)throw Missing();}
    private static AccessCommandException Missing()=>new("resourceNotFound","Branch extension not found.");
    private static string Name(string? v)=>!string.IsNullOrWhiteSpace(v)&&v.Length<=500?v:throw InvalidRequest();
    private static void ValidateList(HttpContext h){var (f,c)=AccessDirectoryHttp.Parse(h.Request.Query);if(c is not null||f.Limit<200&&h.Request.Path.Value!.EndsWith("/versions"))throw new AccessCommandException("unsupportedFilter","Use limit=200 for branch extension versions.");}
    private static FieldDefinition[] Fields(ExtensionFieldRequest[]? fields)
    {
        if(fields is null||fields.Length>200||fields.Select(x=>x.Id).Distinct().Count()!=fields.Length)throw InvalidRequest();
        return fields.Select(x=>{
            if(x.MaxLength is <1 or >10000||x.Id==Guid.Empty||x.Code!=x.Id.ToString("N")||x.Required||!x.Nullable||!x.Editable||x.Computed||x.UnitId is not null||x.Min is not null||x.Max is not null||x.DefaultValue is not null&&x.DefaultValue.Value.ValueKind!=System.Text.Json.JsonValueKind.Null||x.TargetEntityTypeId is not null)throw InvalidRequest();
            var kind=x.Kind switch{"text"=>FieldKind.Text,"number"=>FieldKind.Number,"date"=>FieldKind.Date,"boolean"=>FieldKind.Boolean,_=>throw InvalidRequest()};
            return new FieldDefinition(x.Id,Name(x.Label),kind,nullable:true,filterable:x.Filterable,maxLength:x.MaxLength??4000);
        }).ToArray();
    }
    private static object Field(FieldDefinition x)=>new{id=x.Id,code=x.Id.ToString("N"),label=x.Name,kind=x.Kind.ToString().ToLowerInvariant(),required=x.Required,nullable=x.Nullable,editable=x.Editable,computed=x.Computed,filterable=x.Filterable,unitId=x.UnitId,min=x.Minimum?.ToString(System.Globalization.CultureInfo.InvariantCulture),max=x.Maximum?.ToString(System.Globalization.CultureInfo.InvariantCulture),maxLength=x.MaxLength,defaultValue=(object?)null,targetEntityTypeId=x.ReferenceTypeId};
    private static object Type(BranchSchemaView[] all){var v=all.OrderByDescending(x=>x.Number).First();return new{id=BranchSchemas.TypeId,version=all.Sum(x=>x.Version).ToString(),code="branch",name="Параметры отделения",scopeKind="branch",fields=v.Fields.Select(Field).ToArray(),workflowDefinitionId=(Guid?)null,createdAt=all.Min(x=>x.CreatedAt),updatedAt=all.Max(x=>x.UpdatedAt),archived=false,publishedVersionId=all.Where(x=>x.State==DefinitionState.Published).OrderByDescending(x=>x.Number).Select(x=>(Guid?)x.Id).FirstOrDefault()};}
    private static object Version(BranchSchemaView v,BranchSchemaView[] all)=>new{id=v.Id,version=v.Version.ToString(),baseVersionId=all.Where(x=>x.Number==v.Number-1).Select(x=>(Guid?)x.Id).FirstOrDefault(),name=v.Name,fields=v.Fields.Select(Field).ToArray(),workflowDefinitionId=(Guid?)null,createdAt=v.CreatedAt,updatedAt=v.UpdatedAt,archived=false,state=v.State.ToString().ToLowerInvariant(),entityTypeId=BranchSchemas.TypeId};
}
