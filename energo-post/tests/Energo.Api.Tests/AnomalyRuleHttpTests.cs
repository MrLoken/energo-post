using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class AnomalyRuleHttpTests(PostgreSqlFixture fixture)
{
    [PostgreSqlFact]
    public async Task Rules_can_be_managed_within_scope_with_etags_and_atomic_events()
    {
        var since = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var writer = Guid.NewGuid();
        var reader = Guid.NewGuid();
        var outsider = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var otherBranch = Guid.NewGuid();
        await using var scope = fixture.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<EnergoDbContext>();
        foreach (var user in new[] { writer, reader, outsider })
            db.Users.Add(new AppUser { Id = user, UserName = user.ToString(), Email = $"{user:N}@example.invalid",
                DisplayName = "Synthetic", SecurityStamp = Guid.NewGuid().ToString() });
        var change = new ChangeContext(writer, DateTimeOffset.UtcNow, 1, "Synthetic analytics scope");
        void Add<T>(T aggregate) where T : AggregateRoot =>
            services.GetRequiredService<IAggregateRepository<T>>().Add(aggregate, change);
        var region = new Region(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Region");
        var catalog = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Objects", CatalogKind.ObjectTypes);
        var type = new CatalogItem(Guid.NewGuid(), catalog.Id, "branch", "Branch");
        Add(region);
        Add(catalog);
        Add(type);
        foreach (var id in new[] { branch, otherBranch })
            Add(new Branch(id, id.ToString("N"), "Branch", new("123456", "Region", "City", "Street", "1"), type.Id,
                1, new(since, null), new(region.Id, 100, "UTC", []), []));
        Add(new RoleAssignment(Guid.NewGuid(), writer, Role.Manager, AccessScope.Branches([branch])));
        Add(new RoleAssignment(Guid.NewGuid(), reader, Role.Employee, AccessScope.Branches([branch])));
        Add(new RoleAssignment(Guid.NewGuid(), outsider, Role.Manager, AccessScope.Branches([otherBranch])));
        await services.GetRequiredService<IUnitOfWork>().CommitAsync();

        await using var factory = new CalculationRunHttpTests.Factory();
        using var client = factory.CreateClient();
        const string directory = "/api/v1/anomaly-rules";
        AnomalyRuleRequest Rule(string name, string threshold, bool enabled = true) =>
            new(name, "spike", null, new("branches", null, [branch]), threshold, 4, enabled);
        var request = Rule("Winter baseline", "1.5");
        using var denied = await CalculationRunHttpTests.Send(client, reader, directory, request, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var outside = await CalculationRunHttpTests.Send(client, writer, directory,
            request with { Scope = new("branches", null, [branch, otherBranch]) }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        using var invalid = await CalculationRunHttpTests.Send(client, writer, directory, request with { Threshold = "1" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);

        var key = Guid.NewGuid();
        using var create = await CalculationRunHttpTests.Send(client, writer, directory, request, key);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal("\"1\"", create.Headers.ETag?.Tag);
        var original = (await create.Content.ReadFromJsonAsync<AnomalyRuleResponse>())!;
        var path = $"{directory}/{original.Id:D}";
        Assert.Equal(path, create.Headers.Location?.OriginalString);
        Assert.Equal(4, original.MinimumHistoryPeriods);
        Assert.Equal("1.5", original.Threshold);
        Assert.Equal([branch], original.Scope.BranchIds);
        using var replay = await CalculationRunHttpTests.Send(client, writer, directory, request, key);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(original.Id, (await replay.Content.ReadFromJsonAsync<AnomalyRuleResponse>())!.Id);
        using var hidden = await CalculationRunHttpTests.Send(client, outsider, path);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var get = await CalculationRunHttpTests.Send(client, reader, path);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("\"1\"", get.Headers.ETag?.Tag);

        var changed = Rule("Winter baseline lowered", "1.2", false);
        async Task<HttpResponseMessage> Update(string? etag)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(changed) };
            message.Headers.Add("X-Calculation-Test-Actor", writer.ToString("D"));
            message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            if (etag is not null) message.Headers.Add("If-Match", etag);
            return await client.SendAsync(message);
        }
        using var missingTag = await Update(null);
        Assert.Equal((HttpStatusCode)428, missingTag.StatusCode);
        using var update = await Update(create.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var edited = (await update.Content.ReadFromJsonAsync<AnomalyRuleResponse>())!;
        Assert.Equal("1.2", edited.Threshold);
        Assert.False(edited.Enabled);
        using var stale = await Update(create.Headers.ETag.Tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var filter = $"{directory}?branchId={branch:D}&q=winter";
        using var list = await CalculationRunHttpTests.Send(client, reader, filter);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var current = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Equal(original.Id, current.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid());
        using var archive = await CalculationRunHttpTests.Send(client, writer, path + "/archive", new { reason = "Retire rule" },
            Guid.NewGuid(), update.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.True((await archive.Content.ReadFromJsonAsync<AnomalyRuleResponse>())!.Archived);
        using var active = await CalculationRunHttpTests.Send(client, reader, filter);
        using var activeJson = JsonDocument.Parse(await active.Content.ReadAsStringAsync());
        Assert.Empty(activeJson.RootElement.GetProperty("items").EnumerateArray());
        using var history = await CalculationRunHttpTests.Send(client, reader, filter + "&archived=true");
        using var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        Assert.True(historyJson.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("archived").GetBoolean());

        var types = await db.Database.SqlQuery<string>($"""
            SELECT "Type" AS "Value" FROM exchange.outbox_messages
            WHERE "Payload"->>'AggregateId' = {original.Id.ToString("D")}
            ORDER BY "OccurredAt"
            """).ToArrayAsync();
        Assert.Equal(new[] { "createAnomalyRule.v1", "updateAnomalyRule.v1", "archiveAnomalyRule.v1" }, types);
    }
}
