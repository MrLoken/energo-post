using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Domain.Modules.Access;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
namespace Energo.Api.Tests;
[Collection("PostgreSQL")]
public sealed class BranchSchemaHttpTests(PostgreSqlFixture fixture)
{
    private sealed class Auth(IOptionsMonitor<AuthenticationSchemeOptions> o,ILoggerFactory l,UrlEncoder e):AuthenticationHandler<AuthenticationSchemeOptions>(o,l,e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()=>Task.FromResult(Guid.TryParse(Request.Headers["X-Test-User"],out var id)?AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,id.ToString())],"Test")),"Test")):AuthenticateResult.NoResult());
    }
    private sealed class Factory:WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder b)
        {
            b.UseEnvironment("Testing").UseSetting("ConnectionStrings:Database",Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE")).UseSetting("Jwt:SigningKey","synthetic-schema-test-signing-key-at-least-32-bytes");
            b.ConfigureTestServices(s=>s.AddAuthentication(o=>{o.DefaultAuthenticateScheme="Test";o.DefaultChallengeScheme="Test";}).AddScheme<AuthenticationSchemeOptions,Auth>("Test",_=>{}));
        }
    }
    private static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body,string? version=null,Guid? key=null)
    {
        using var r=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};r.Headers.Add("Idempotency-Key",(key??Guid.NewGuid()).ToString());if(version is not null)r.Headers.Add("If-Match","\""+version+"\"");return await c.SendAsync(r);
    }
    [PostgreSqlFact]
    public async Task Published_fields_persist_and_only_administrator_can_publish_with_version_and_replay_checks()
    {
        var admin=Guid.NewGuid();var employee=Guid.NewGuid();
        await using(var setup=fixture.Services.CreateAsyncScope())
        {
            var sp=setup.ServiceProvider;var db=sp.GetRequiredService<EnergoDbContext>();
            foreach(var id in new[]{admin,employee})db.Users.Add(new AppUser{Id=id,UserName=id.ToString(),Email=$"{id:N}@example.invalid",DisplayName="Synthetic",SecurityStamp=Guid.NewGuid().ToString()});
            foreach(var (id,role) in new[]{(admin,Role.Administrator),(employee,Role.Employee)})sp.GetRequiredService<IAggregateRepository<RoleAssignment>>().Add(new(Guid.NewGuid(),id,role,AccessScope.Network()),new(admin,DateTimeOffset.UtcNow,1,"Schema test"));
            await sp.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        await using var f=new Factory();using var c=f.CreateClient();c.DefaultRequestHeaders.Add("X-Test-User",admin.ToString());
        var fields=new List<object>();var ids=new List<Guid>();
        foreach(var kind in new[]{"text","number","date","boolean"}){var id=Guid.NewGuid();ids.Add(id);fields.Add(new{id,code=id.ToString("N"),label=kind+id.ToString("N"),kind,required=false,nullable=true,editable=true,computed=false,filterable=true,unitId=(Guid?)null,min=(string?)null,max=(string?)null,maxLength=4000,defaultValue=(object?)null,targetEntityTypeId=(Guid?)null});}
        var definitions=await c.GetFromJsonAsync<JsonElement>("/api/v1/entity-types?limit=200");var existing=definitions.GetProperty("items").EnumerateArray().ToArray();HttpResponseMessage created;
        const string typeId="24ef3940-7356-5e57-a289-6461108d1d03";
        if(existing.Length==0)created=await Post(c,"/api/v1/entity-types",new{code="branch",name="Branch parameters",scopeKind="branch",fields,workflowDefinitionId=(Guid?)null});
        else{
            var current=existing[0];fields.InsertRange(0,current.GetProperty("fields").EnumerateArray().Select(x=>(object)x.Clone()));
            created=await Post(c,$"/api/v1/entity-types/{typeId}/versions",new{baseVersionId=current.GetProperty("publishedVersionId").ValueKind==JsonValueKind.String?current.GetProperty("publishedVersionId").GetString():null,name="Branch parameters",fields,workflowDefinitionId=(Guid?)null},current.GetProperty("version").GetString());
        }
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        var versions=await c.GetFromJsonAsync<JsonElement>($"/api/v1/entity-types/{typeId}/versions?limit=200");var draft=versions.GetProperty("items").EnumerateArray().Single(v=>v.GetProperty("state").GetString()=="draft"&&v.GetProperty("fields").EnumerateArray().Any(x=>x.GetProperty("id").GetGuid()==ids[0]));
        var route=$"/api/v1/entity-type-versions/{draft.GetProperty("id").GetString()}/publish";var version=draft.GetProperty("version").GetString();
        c.DefaultRequestHeaders.Remove("X-Test-User");c.DefaultRequestHeaders.Add("X-Test-User",employee.ToString());using(var denied=await Post(c,route,new{reason="Not allowed"},version))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        c.DefaultRequestHeaders.Remove("X-Test-User");c.DefaultRequestHeaders.Add("X-Test-User",admin.ToString());var key=Guid.NewGuid();using(var published=await Post(c,route,new{reason="Publish optional parameters"},version,key))Assert.Equal(HttpStatusCode.OK,published.StatusCode);using(var replay=await Post(c,route,new{reason="Publish optional parameters"},version,key))Assert.Equal(HttpStatusCode.OK,replay.StatusCode);
        using(var stale=await Post(c,route,new{reason="Stale publish"},version))Assert.Equal(HttpStatusCode.PreconditionFailed,stale.StatusCode);
        var stored=await c.GetFromJsonAsync<JsonElement>($"/api/v1/entity-type-versions/{draft.GetProperty("id").GetString()}");Assert.Equal("published",stored.GetProperty("state").GetString());foreach(var id in ids)Assert.Contains(stored.GetProperty("fields").EnumerateArray(),x=>x.GetProperty("id").GetGuid()==id);
    }
}
