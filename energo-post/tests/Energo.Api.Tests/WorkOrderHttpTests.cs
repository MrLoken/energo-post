using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class WorkOrderHttpTests(PostgreSqlFixture fixture)
{
    // Only authentication is substituted; application authorization reads real users and role assignments.
    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Guid.TryParse(Request.Headers["X-Test-User"], out var id)) return Task.FromResult(AuthenticateResult.NoResult());
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "Test")), "Test")));
        }
    }
    private sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing").UseSetting("ConnectionStrings:Database", Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE"))
                .UseSetting("Jwt:SigningKey", "synthetic-work-order-test-signing-key-32-chars");
            builder.ConfigureTestServices(services => services.AddAuthentication(o =>
            { o.DefaultAuthenticateScheme = "Test"; o.DefaultChallengeScheme = "Test"; })
                .AddScheme<AuthenticationSchemeOptions, TestAuthentication>("Test", _ => { }));
        }
    }
    private sealed record Seed(Guid Branch, Guid WorkType, Guid Manager, Guid Employee, Guid Other, Guid Item);
    private async Task<Seed> Prepare()
    {
        await using var scope = fixture.Services.CreateAsyncScope(); var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<EnergoDbContext>(); var at = DateTimeOffset.UtcNow;
        var manager = Guid.NewGuid(); var employee = Guid.NewGuid(); var other = Guid.NewGuid(); var region = Guid.NewGuid(); var branch = Guid.NewGuid();
        foreach (var id in new[] { manager, employee, other })
            db.Users.Add(new AppUser { Id = id, UserName = id.ToString(), Email = $"{id:N}@example.invalid", DisplayName = "Synthetic", SecurityStamp = Guid.NewGuid().ToString() });
        void Add<T>(T aggregate) where T : AggregateRoot => sp.GetRequiredService<IAggregateRepository<T>>().Add(aggregate, new(manager, at, 1, "Synthetic maintenance fixture"));
        Add(new Region(region, region.ToString("N"), "Synthetic"));
        var types = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Objects", CatalogKind.ObjectTypes);
        var works = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Works", CatalogKind.WorkTypes);
        Add(types); Add(works);
        var objectType = new CatalogItem(Guid.NewGuid(), types.Id, "branch", "Branch"); var workType = new CatalogItem(Guid.NewGuid(), works.Id, "repair", "Repair");
        Add(objectType); Add(workType);
        Add(new Branch(branch, branch.ToString("N"), "Test branch", new Address("123456", "Region", "City", "Street", "1"), objectType.Id, 1,
            new EffectivePeriod(at.AddYears(-1), null), new BranchParameters(region, 100m, "Europe/Moscow", []), []));
        Add(new RoleAssignment(Guid.NewGuid(), manager, Role.Manager, AccessScope.Branches([branch])));
        Add(new RoleAssignment(Guid.NewGuid(), employee, Role.Employee, AccessScope.Branches([branch])));
        Add(new RoleAssignment(Guid.NewGuid(), other, Role.Manager, AccessScope.Region(Guid.NewGuid())));
        await sp.GetRequiredService<IUnitOfWork>().CommitAsync();
        return new(branch, workType.Id, manager, employee, other, Guid.NewGuid());
    }
    private static object CreateBody(Seed s, Guid? assignee = null) => new
    {
        branchId = s.Branch, equipmentId = (Guid?)null, workTypeId = s.WorkType, title = "Repair fixture", description = "Replace damaged fixture",
        scheduledAt = DateTimeOffset.UtcNow.AddDays(-2), dueAt = DateTimeOffset.UtcNow.AddDays(-1), assigneeId = assignee ?? s.Employee,
        contractorId = (Guid?)null, checklist = new[] { new { id = s.Item, label = "Completed safely", required = true } }, plannedCost = "12.34", fields = new { }
    };
    private static async Task<(HttpStatusCode Status, JsonElement Json)> Send(HttpClient client, Guid actor, string path, object? body = null, string? version = null, Guid? key = null, bool post = false)
    {
        using var request = new HttpRequestMessage(body is null && !post ? HttpMethod.Get : HttpMethod.Post, "/api/v1/" + path);
        request.Headers.Add("X-Test-User", actor.ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        if (body is not null || post) request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        using var response = await client.SendAsync(request); var content = await response.Content.ReadAsStringAsync();
        try { using var parsed = JsonDocument.Parse(content); return (response.StatusCode, parsed.RootElement.Clone()); }
        catch (JsonException) { throw new InvalidOperationException($"{response.StatusCode}: {content}"); }
    }
    private static string Version(JsonElement work) => work.GetProperty("version").GetString()!;
    private static Guid Id(JsonElement work) => work.GetProperty("id").GetGuid();
    private static void Status(HttpStatusCode expected, (HttpStatusCode Status, JsonElement Json) response) =>
        Assert.True(response.Status == expected, $"Expected {expected}, got {response.Status}: {response.Json}");

    [PostgreSqlFact] public async Task Lifecycle_is_persisted_and_repeat_does_not_duplicate_work_or_notifications()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var key = Guid.NewGuid(); var body = CreateBody(s);
        var created = await Send(client, s.Manager, "work-orders", body, key: key); Status(HttpStatusCode.Created, created);
        var work = created.Json; var id = Id(work); Assert.True(work.GetProperty("overdue").GetBoolean());
        var repeat = await Send(client, s.Manager, "work-orders", body, key: key); Status(HttpStatusCode.Created, repeat); Assert.Equal(id, Id(repeat.Json));
        var start = await Send(client, s.Employee, $"work-orders/{id}/start", new { reason = "Started" }, Version(work)); Status(HttpStatusCode.OK, start);
        var submission = await Send(client, s.Employee, $"work-orders/{id}/submit", new
        { answers = new[] { new { itemId = s.Item, done = true, comment = "Checked wiring" } }, fileIds = Array.Empty<Guid>(), actualCost = "10.25", comment = "Done" }, Version(start.Json));
        Status(HttpStatusCode.OK, submission);
        var accepted = await Send(client, s.Manager, $"work-orders/{id}/accept", new { reason = "Inspected" }, Version(submission.Json)); Status(HttpStatusCode.OK, accepted);
        Assert.Equal("accepted", accepted.Json.GetProperty("status").GetString()); Assert.False(accepted.Json.GetProperty("overdue").GetBoolean());
        Assert.Equal("10.25", accepted.Json.GetProperty("actualCost").GetString());
        var archived = await Send(client, s.Manager, $"work-orders/{id}/archive", new { reason = "Closed" }, Version(accepted.Json)); Status(HttpStatusCode.OK, archived);
        await using var scope = fixture.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var row = await db.Set<WorkOrderRow>().AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.True(row.Archived); Assert.Equal("Checked wiring", row.Checklist.Single().Comment);
        Assert.Equal(1, await db.Set<NotificationRow>().CountAsync(x => x.RelatedEntityId == id));
        Assert.Equal(5, await db.Set<AuditEntryRow>().CountAsync(x => x.EntityId == id));
        var acceptanceEvent = await db.Set<AuditEntryRow>().SingleAsync(x => x.EntityId == id && x.Action == "workAccepted");
        Assert.True(await db.OutboxMessages.AnyAsync(x => x.Type == "acceptWorkOrder.v1" && x.Id == acceptanceEvent.Id));
    }

    [PostgreSqlFact] public async Task Authorization_versions_and_invalid_submission_do_not_change_work()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var create = await Send(client, s.Manager, "work-orders", CreateBody(s)); Status(HttpStatusCode.Created, create); var id = Id(create.Json);
        Status(HttpStatusCode.NotFound, await Send(client, s.Other, $"work-orders/{id}"));
        Status(HttpStatusCode.Forbidden, await Send(client, s.Employee, "work-orders", CreateBody(s)));
        Status(HttpStatusCode.PreconditionRequired, await Send(client, s.Employee, $"work-orders/{id}/start", new { reason = "No version" }));
        Status(HttpStatusCode.PreconditionFailed, await Send(client, s.Employee, $"work-orders/{id}/start", new { reason = "Stale" }, "99"));
        Status(HttpStatusCode.Conflict, await Send(client, s.Manager, $"work-orders/{id}/archive", new { reason = "Too early" }, "1"));
        var start = await Send(client, s.Employee, $"work-orders/{id}/start", new { reason = "Start" }, "1"); Status(HttpStatusCode.OK, start);
        Status(HttpStatusCode.UnprocessableEntity, await Send(client, s.Employee, $"work-orders/{id}/submit", new
        { answers = new[] { new { itemId = s.Item, done = false, comment = (string?)null } }, fileIds = Array.Empty<Guid>(), actualCost = (string?)null, comment = "Incomplete" }, "2"));
        var unchanged = await Send(client, s.Manager, $"work-orders/{id}"); Assert.Equal("2", Version(unchanged.Json));
        var foreignList = await Send(client, s.Other, $"work-orders?branchId={s.Branch}"); Status(HttpStatusCode.OK, foreignList);
        Assert.Empty(foreignList.Json.GetProperty("items").EnumerateArray());
    }

    [PostgreSqlFact] public async Task Manager_cannot_accept_own_submission_and_can_return_then_cancel()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var create = await Send(client, s.Manager, "work-orders", CreateBody(s, s.Manager)); Status(HttpStatusCode.Created, create); var id = Id(create.Json);
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/start", new { reason = "Start" }, "1"));
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/submit", new
        { answers = new[] { new { itemId = s.Item, done = true, comment = (string?)null } }, fileIds = Array.Empty<Guid>(), actualCost = (string?)null, comment = "Done" }, "2"));
        var denied = await Send(client, s.Manager, $"work-orders/{id}/accept", new { reason = "Self" }, "3"); Status(HttpStatusCode.Conflict, denied);
        Assert.Equal("separationOfDuties", denied.Json.GetProperty("code").GetString());
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/return", new { reason = "Redo" }, "3"));
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/cancel", new { reason = "Cancelled" }, "4"));
    }

    [PostgreSqlFact] public async Task Assignment_reschedule_filters_and_cursor_binding_work_together()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var first = await Send(client, s.Manager, "work-orders", CreateBody(s, s.Manager)); Status(HttpStatusCode.Created, first); var id = Id(first.Json);
        Status(HttpStatusCode.Forbidden, await Send(client, s.Employee, $"work-orders/{id}/start", new { reason = "Not assigned" }, "1"));
        Status(HttpStatusCode.NotFound, await Send(client, s.Manager, $"work-orders/{id}/assign", new { assigneeId = s.Other, contractorId = (Guid?)null, reason = "Outside scope" }, "1"));
        var assignment = new { assigneeId = s.Employee, contractorId = (Guid?)null, reason = "Reassigned" }; var key = Guid.NewGuid();
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/assign", assignment, "1", key));
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/assign", assignment, "1", key));
        var start = DateTimeOffset.UtcNow.AddDays(1); var due = start.AddHours(2);
        Status(HttpStatusCode.OK, await Send(client, s.Manager, $"work-orders/{id}/reschedule", new { scheduledAt = start, dueAt = due, reason = "New date" }, "2"));
        var second = await Send(client, s.Manager, "work-orders", CreateBody(s)); Status(HttpStatusCode.Created, second);
        var page = await Send(client, s.Manager, $"work-orders?branchId={s.Branch}&limit=1&status=planned"); Status(HttpStatusCode.OK, page);
        Assert.Single(page.Json.GetProperty("items").EnumerateArray()); var cursor = page.Json.GetProperty("nextCursor").GetString(); Assert.NotNull(cursor);
        var next = await Send(client, s.Manager, $"work-orders?branchId={s.Branch}&limit=1&status=planned&cursor={Uri.EscapeDataString(cursor)}"); Status(HttpStatusCode.OK, next);
        Assert.Single(next.Json.GetProperty("items").EnumerateArray());
        Assert.NotEqual(Id(page.Json.GetProperty("items")[0]), Id(next.Json.GetProperty("items")[0]));
        Status(HttpStatusCode.BadRequest, await Send(client, s.Manager, $"work-orders?branchId={s.Branch}&limit=1&status=accepted&cursor={Uri.EscapeDataString(cursor)}"));
        var window = await Send(client, s.Manager, $"work-orders?branchId={s.Branch}&from={Uri.EscapeDataString(start.ToString("O"))}&to={Uri.EscapeDataString(due.AddHours(1).ToString("O"))}");
        Status(HttpStatusCode.OK, window); Assert.Equal(id, Id(Assert.Single(window.Json.GetProperty("items").EnumerateArray())));
        await using var scope = fixture.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.Equal(2, await db.Set<NotificationRow>().CountAsync(x => x.RelatedEntityId == id));
        var stored = await db.Set<WorkOrderRow>().AsNoTracking().SingleAsync(x => x.Id == id);
        var change = Assert.Single(stored.ScheduleHistory); Assert.Equal("New date", change.Reason);
        Assert.Equal(s.Manager, change.ActorId); Assert.True(change.PreviousDue < change.DueAt);
    }

    [PostgreSqlFact] public async Task Invalid_body_and_changed_idempotency_payload_are_rejected()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var key = Guid.NewGuid(); var body = CreateBody(s);
        var created = await Send(client, s.Manager, "work-orders", body, key: key); Status(HttpStatusCode.Created, created);
        Status(HttpStatusCode.Conflict, await Send(client, s.Manager, "work-orders", CreateBody(s, s.Manager), key: key));
        var json = JsonSerializer.SerializeToNode(body)!; json["unexpected"] = true;
        Status(HttpStatusCode.BadRequest, await Send(client, s.Manager, "work-orders", json));
        json.AsObject().Remove("unexpected"); json.AsObject().Remove("assigneeId");
        Status(HttpStatusCode.BadRequest, await Send(client, s.Manager, "work-orders", json));
    }

    [PostgreSqlFact] public async Task Notifications_are_private_idempotent_and_versioned()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var created = await Send(client, s.Manager, "work-orders", CreateBody(s)); Status(HttpStatusCode.Created, created);
        var page = await Send(client, s.Employee, $"notifications?branchId={s.Branch}"); Status(HttpStatusCode.OK, page);
        var item = Assert.Single(page.Json.GetProperty("items").EnumerateArray()); var id = Id(item);
        Assert.Equal(8, item.EnumerateObject().Count()); Assert.Equal("workOrder", item.GetProperty("targetType").GetString());
        Assert.Equal(Id(created.Json), item.GetProperty("targetId").GetGuid()); Assert.Equal(JsonValueKind.Null, item.GetProperty("readAt").ValueKind);
        var managerPage = await Send(client, s.Manager, $"notifications?branchId={s.Branch}"); Status(HttpStatusCode.OK, managerPage);
        Assert.Empty(managerPage.Json.GetProperty("items").EnumerateArray());
        Status(HttpStatusCode.NotFound, await Send(client, s.Manager, $"notifications/{id}/read", version: "1", post: true));
        Status(HttpStatusCode.PreconditionRequired, await Send(client, s.Employee, $"notifications/{id}/read", post: true));
        Status(HttpStatusCode.BadRequest, await Send(client, s.Employee, $"notifications/{id}/read", new { unexpected = true }, "1"));
        var key = Guid.NewGuid(); var read = await Send(client, s.Employee, $"notifications/{id}/read", version: "1", key: key, post: true); Status(HttpStatusCode.OK, read);
        Assert.Equal("2", Version(read.Json)); Assert.NotEqual(JsonValueKind.Null, read.Json.GetProperty("readAt").ValueKind);
        var replay = await Send(client, s.Employee, $"notifications/{id}/read", version: "1", key: key, post: true); Status(HttpStatusCode.OK, replay);
        Assert.Equal(read.Json.ToString(), replay.Json.ToString());
        Status(HttpStatusCode.PreconditionFailed, await Send(client, s.Employee, $"notifications/{id}/read", version: "1", post: true));
        var again = await Send(client, s.Employee, $"notifications/{id}/read", version: "2", post: true); Status(HttpStatusCode.OK, again);
        Assert.Equal(read.Json.ToString(), again.Json.ToString());
        await using var scope = fixture.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.Equal(2, await db.Set<AuditEntryRow>().CountAsync(x => x.EntityType == "Notification" && x.EntityId == id));
        var audit = await db.Set<AuditEntryRow>().SingleAsync(x => x.EntityType == "Notification" && x.EntityId == id && x.Action == "notificationRead");
        Assert.True(await db.OutboxMessages.AnyAsync(x => x.Id == audit.Id && x.Type == "markNotificationRead.v1"));
        // Revocation must be checked before returning a cached command receipt.
        await db.Set<RoleAssignmentRow>().Where(x => x.UserId == s.Employee).ExecuteUpdateAsync(x => x.SetProperty(r => r.Archived, true));
        Status(HttpStatusCode.Forbidden, await Send(client, s.Employee, $"notifications/{id}/read", version: "1", key: key, post: true));
    }

    [PostgreSqlFact] public async Task Notifications_paginate_without_exposing_unavailable_targets()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var created = await Send(client, s.Manager, "work-orders", CreateBody(s)); Status(HttpStatusCode.Created, created);
        Status(HttpStatusCode.Created, await Send(client, s.Manager, "work-orders", CreateBody(s)));
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAggregateRepository<Energo.Domain.Modules.Maintenance.Notification>>();
            repo.Add(new(Guid.NewGuid(), s.Employee, Guid.NewGuid(), "Unknown target must be hidden"), new(s.Manager, DateTimeOffset.UtcNow, 1, "Test"));
            repo.Add(new(Guid.NewGuid(), s.Other, Id(created.Json), "Recipient without branch access"), new(s.Manager, DateTimeOffset.UtcNow, 1, "Test"));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        var page = await Send(client, s.Employee, $"notifications?branchId={s.Branch}&limit=1"); Status(HttpStatusCode.OK, page);
        var first = Assert.Single(page.Json.GetProperty("items").EnumerateArray()); var cursor = Uri.EscapeDataString(page.Json.GetProperty("nextCursor").GetString()!);
        var next = await Send(client, s.Employee, $"notifications?branchId={s.Branch}&limit=1&cursor={cursor}"); Status(HttpStatusCode.OK, next);
        Assert.NotEqual(Id(first), Id(Assert.Single(next.Json.GetProperty("items").EnumerateArray())));
        Assert.Equal(JsonValueKind.Null, next.Json.GetProperty("nextCursor").ValueKind);
        Status(HttpStatusCode.BadRequest, await Send(client, s.Manager, $"notifications?branchId={s.Branch}&limit=1&cursor={cursor}"));
        Status(HttpStatusCode.BadRequest, await Send(client, s.Employee, $"notifications?branchId={s.Branch}&limit=1&q=changed&cursor={cursor}"));
        var other = await Send(client, s.Other, "notifications"); Status(HttpStatusCode.OK, other); Assert.Empty(other.Json.GetProperty("items").EnumerateArray());
        var all = await Send(client, s.Employee, "notifications"); Status(HttpStatusCode.OK, all); Assert.Equal(2, all.Json.GetProperty("items").GetArrayLength());
    }

    [PostgreSqlFact] public async Task Notification_preview_preserves_unicode_and_full_stored_message()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        var work = await Send(client, s.Manager, "work-orders", CreateBody(s)); Status(HttpStatusCode.Created, work);
        var text = string.Concat(Enumerable.Repeat("😀", 501)); var id = Guid.NewGuid();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IAggregateRepository<Energo.Domain.Modules.Maintenance.Notification>>()
                .Add(new(id, s.Employee, Id(work.Json), text), new(s.Manager, DateTimeOffset.UtcNow, 1, "Unicode test"));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        var page = await Send(client, s.Employee, $"notifications?branchId={s.Branch}"); Status(HttpStatusCode.OK, page);
        var preview = page.Json.GetProperty("items").EnumerateArray().Single(x => Id(x) == id).GetProperty("body").GetString()!;
        Assert.Equal(string.Concat(Enumerable.Repeat("😀", 499)) + "…", preview);
        await using var verify = fixture.Services.CreateAsyncScope();
        Assert.Equal(text, (await verify.ServiceProvider.GetRequiredService<EnergoDbContext>().Set<NotificationRow>().SingleAsync(x => x.Id == id)).Message);
    }

    [PostgreSqlFact] public async Task Calendar_has_scoped_projection_and_its_own_cursor_namespace()
    {
        var s = await Prepare(); await using var app = new Factory(); using var client = app.CreateClient();
        Status(HttpStatusCode.Created, await Send(client, s.Manager, "work-orders", CreateBody(s)));
        Status(HttpStatusCode.Created, await Send(client, s.Manager, "work-orders", CreateBody(s)));
        var page = await Send(client, s.Employee, $"calendar?branchId={s.Branch}&limit=1"); Status(HttpStatusCode.OK, page);
        var item = Assert.Single(page.Json.GetProperty("items").EnumerateArray());
        Assert.Equal(s.Branch, item.GetProperty("branchId").GetGuid()); Assert.True(item.GetProperty("overdue").GetBoolean());
        Assert.Equal(7, item.EnumerateObject().Count()); Assert.False(item.TryGetProperty("actualCost", out _));
        var cursor = page.Json.GetProperty("nextCursor").GetString()!;
        var next = await Send(client, s.Employee, $"calendar?branchId={s.Branch}&limit=1&cursor={Uri.EscapeDataString(cursor)}"); Status(HttpStatusCode.OK, next);
        Assert.NotEqual(item.GetProperty("workOrderId").GetGuid(), Assert.Single(next.Json.GetProperty("items").EnumerateArray()).GetProperty("workOrderId").GetGuid());
        Status(HttpStatusCode.BadRequest, await Send(client, s.Employee, $"work-orders?branchId={s.Branch}&limit=1&cursor={Uri.EscapeDataString(cursor)}"));
        var outside = await Send(client, s.Other, $"calendar?branchId={s.Branch}"); Status(HttpStatusCode.OK, outside); Assert.Empty(outside.Json.GetProperty("items").EnumerateArray());
        Status(HttpStatusCode.BadRequest, await Send(client, s.Employee, "calendar?status=planned"));
        Status(HttpStatusCode.BadRequest, await Send(client, s.Employee, "calendar?from=2026-01-02T00:00:00Z&to=2026-01-01T00:00:00Z"));
    }
}
