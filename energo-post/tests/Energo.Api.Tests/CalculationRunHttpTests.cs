using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Exchange;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class CalculationRunHttpTests(PostgreSqlFixture fixture)
{
    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(1);

    [PostgreSqlFact]
    public async Task Background_worker_publishes_real_lines_and_acknowledges_the_outbox_event_once()
    {
        var seed = await Prepare();
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        var key = Guid.NewGuid();
        var body = new { branchIds = Array.Empty<Guid>(), period = new { from = From, to = To }, reason = "Synthetic recalculation" };
        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs", body, key);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var queued = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>())!;
        Assert.Equal("queued", queued.State);
        Assert.Equal($"/api/v1/jobs/{queued.Id:D}", start.Headers.Location!.OriginalString);
        Assert.Equal("\"1\"", start.Headers.ETag!.Tag);
        using var notReady = await Send(client, seed.Operator, start.Headers.Location.OriginalString + "/result");
        Assert.Equal(HttpStatusCode.Conflict, notReady.StatusCode);
        using (var error = JsonDocument.Parse(await notReady.Content.ReadAsStringAsync()))
            Assert.Equal("jobNotReady", error.RootElement.GetProperty("code").GetString());
        using var replay = await Send(client, seed.Operator, "/api/v1/calculation-runs", body, key);
        Assert.Equal(queued, await replay.Content.ReadFromJsonAsync<CalculationJobResponse>());
        using var hidden = await Send(client, seed.Observer, start.Headers.Location.OriginalString);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var forbidden = await Send(client, seed.Observer, "/api/v1/calculation-runs", body, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var late = await Send(client, seed.Operator, "/api/v1/calculation-runs", body, Guid.NewGuid());
        var toCancel = (await late.Content.ReadFromJsonAsync<CalculationJobResponse>())!;
        using var cancelled = await Send(client, seed.Operator, $"/api/v1/jobs/{toCancel.Id:D}/cancel",
            new { reason = "Cancelled in the queue" }, Guid.NewGuid(), late.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("cancelled", (await cancelled.Content.ReadFromJsonAsync<CalculationJobResponse>())!.State);
        using var noResult = await Send(client, seed.Operator, $"/api/v1/jobs/{toCancel.Id:D}/result");
        Assert.Equal(HttpStatusCode.NotFound, noResult.StatusCode);
        using var firstPage = await Send(client, seed.Operator, $"/api/v1/jobs?limit=1&branchId={seed.Branch:D}");
        Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
        using var page = JsonDocument.Parse(await firstPage.Content.ReadAsStringAsync());
        var cursor = page.RootElement.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        Assert.Equal(queued.Id, page.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
        using var nextPage = await Send(client, seed.Operator, $"/api/v1/jobs?limit=1&branchId={seed.Branch:D}&cursor={Uri.EscapeDataString(cursor)}");
        using var next = JsonDocument.Parse(await nextPage.Content.ReadAsStringAsync());
        Assert.Equal(toCancel.Id, next.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddInfrastructure(Connection());
        builder.Services.AddCalculationWorker();
        using var worker = builder.Build();
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await using var verification = fixture.Services.CreateAsyncScope();
            var db = verification.ServiceProvider.GetRequiredService<EnergoDbContext>();
            var events = await db.Set<AuditEntryRow>().Where(x => x.Action == "calculationRequested"
                && (x.EntityId == queued.Id || x.EntityId == toCancel.Id)).Select(x => x.Id).ToArrayAsync(timeout.Token);
            Assert.Equal(2, events.Length);
            while (await db.Set<InboxEntryRow>().CountAsync(x => x.Consumer == "calculation" && events.Contains(x.EventId),
                timeout.Token) != 2)
                await Task.Delay(100, timeout.Token);

            using var status = await Send(client, seed.Operator, start.Headers.Location.OriginalString);
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            var succeeded = (await status.Content.ReadFromJsonAsync<CalculationJobResponse>())!;
            Assert.Equal("succeeded", succeeded.State);
            Assert.Equal(100, succeeded.Progress);
            Assert.False(succeeded.Cancellable);
            Assert.Equal(succeeded.Id, succeeded.ResultResourceId);
            Assert.Equal("calculation", succeeded.ResultType);
            using var result = await Send(client, seed.Operator, start.Headers.Location.OriginalString + "/result");
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.NotNull(result.Headers.ETag);
            using var json = JsonDocument.Parse(await result.Content.ReadAsStringAsync());
            Assert.Equal("calculation", json.RootElement.GetProperty("kind").GetString());
            var analysisRow = json.RootElement.GetProperty("value").GetProperty("rows")[0];
            Assert.Equal("20", analysisRow.GetProperty("consumption").GetProperty("value").GetString());
            Assert.Equal("100", analysisRow.GetProperty("cost").GetProperty("value").GetString());
            Assert.Equal("0.2", analysisRow.GetProperty("perSquareMeter").GetProperty("value").GetString());
            Assert.Equal("2", analysisRow.GetProperty("perVisitor").GetProperty("value").GetString());
            Assert.Equal(JsonValueKind.Null, analysisRow.GetProperty("percentChange").GetProperty("value").ValueKind);
            var published = await db.Set<CalculationRunRow>().SingleAsync(x => x.Id == queued.Id, timeout.Token);
            Assert.Equal([seed.Branch], published.BranchIds);
            Assert.Equal(64, published.InputVersion!.Length);
            Assert.Contains(published.Inputs, x => x.Type == "periodVolume" && x.RevisionId == seed.Volume);
            var line = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == queued.Id, timeout.Token);
            Assert.Equal(seed.Point, line.PointId);
            Assert.Equal(20m, line.Volume);
            Assert.Equal(100m, line.Net);
            Assert.Equal(0m, line.Vat);
            Assert.False(await db.Set<ConsumptionLineRow>().AnyAsync(x => x.RunId == toCancel.Id, timeout.Token));
            Assert.Equal(2, await db.OutboxMessages.CountAsync(x => events.Contains(x.Id) && x.ProcessedAt != null, timeout.Token));
            var linesPath = $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}&q=POINT";
            using var detail = await Send(client, seed.Observer, linesPath);
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            using var lines = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
            var listed = lines.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Equal(line.Id, listed.GetProperty("id").GetGuid());
            Assert.Equal("20", listed.GetProperty("volume").GetString());
            Assert.Equal("100", listed.GetProperty("cost").GetProperty("gross").GetString());
            Assert.Equal(seed.Volume, listed.GetProperty("sourceObservationIds")[0].GetGuid());
            Assert.Equal(published.InputVersion, listed.GetProperty("quality").GetProperty("inputVersion").GetString());
            using var scopedOut = await Send(client, seed.Observer, linesPath + $"&branchId={Guid.NewGuid():D}");
            using var outside = JsonDocument.Parse(await scopedOut.Content.ReadAsStringAsync());
            Assert.Equal(0, outside.RootElement.GetProperty("items").GetArrayLength());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Publication_rejects_changed_inputs_atomically_and_retry_uses_the_revised_volume()
    {
        var seed = await Prepare();
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var response = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Synthetic" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var job = (await response.Content.ReadFromJsonAsync<CalculationJobResponse>())!;
        var services = new ServiceCollection();
        services.AddLogging().AddInfrastructure(Connection()).AddCalculationWorker();
        await using var provider = services.BuildServiceProvider();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        OutboxLease lease;
        CalculationWork work;
        await using (var start = provider.CreateAsyncScope())
        {
            var outbox = start.ServiceProvider.GetRequiredService<IOutboxStore>();
            lease = Assert.Single(await outbox.ClaimAsync("calculation", [CalculationRuns.StartedEvent], 1, token));
            work = (await start.ServiceProvider.GetRequiredService<CalculationExecution>().BeginAsync(job.Id, token))!;
        }
        async Task<PreparedCalculation> Calculate(CalculationWork calculation)
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CalculationExecution>().CalculateAsync(calculation, token);
        }
        async Task<bool> Publish(Guid jobId, OutboxLease delivery, PreparedCalculation result)
        {
            await using var scope = provider.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            var execution = scope.ServiceProvider.GetRequiredService<CalculationExecution>();
            return await outbox.CompleteAsync(delivery, ct => execution.PublishAsync(jobId, result, ct), token);
        }
        async Task CorrectVolume(decimal value)
        {
            await using var change = fixture.Services.CreateAsyncScope();
            var repository = change.ServiceProvider.GetRequiredService<IAggregateRepository<PeriodObservation>>();
            var volume = (await repository.FindAsync(seed.Volume, token))!;
            volume.Correct(new(From, To), value, ObservationSource.Manual, false, false,
                new(seed.Operator, DateTimeOffset.UtcNow, volume.Version, "Revised volume"));
            await change.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(token);
        }

        var original = await Calculate(work);
        await CorrectVolume(30);
        var failure = await Assert.ThrowsAsync<DomainException>(() => Publish(job.Id, lease, original));
        Assert.Equal("calculationInputsChanged", failure.Code);
        await using var verify = fixture.Services.CreateAsyncScope();
        var db = verify.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.False(await db.Set<ConsumptionLineRow>().AnyAsync(x => x.RunId == job.Id, token));
        Assert.False(await db.Set<InboxEntryRow>().AnyAsync(x => x.EventId == lease.EventId, token));
        var revised = await Calculate(work);
        Assert.True(await Publish(job.Id, lease, revised));
        var line = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == job.Id, token);
        Assert.Equal(30m, line.Volume);
        Assert.Equal(150m, line.Net);

        await CorrectVolume(40);
        using var newerRequest = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Revised" }, Guid.NewGuid());
        var newer = (await newerRequest.Content.ReadFromJsonAsync<CalculationJobResponse>())!;
        var path = $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}";
        using (var pending = await Send(client, seed.Observer, path))
        using (var pendingJson = JsonDocument.Parse(await pending.Content.ReadAsStringAsync()))
            Assert.Equal("calculating", pendingJson.RootElement.GetProperty("items")[0].GetProperty("quality").GetProperty("state").GetString());
        OutboxLease laterLease;
        CalculationWork laterWork;
        await using (var start = provider.CreateAsyncScope())
        {
            laterLease = Assert.Single(await start.ServiceProvider.GetRequiredService<IOutboxStore>()
                .ClaimAsync("calculation", [CalculationRuns.StartedEvent], 1, token));
            laterWork = (await start.ServiceProvider.GetRequiredService<CalculationExecution>().BeginAsync(newer.Id, token))!;
        }
        Assert.True(await Publish(newer.Id, laterLease, await Calculate(laterWork)));
        using var current = await Send(client, seed.Observer, path);
        using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync());
        Assert.Equal("40", currentJson.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("volume").GetString());
        using var history = await Send(client, seed.Observer, path + "&inputVersion=" + revised.Inputs.InputVersion);
        using var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        Assert.Equal("30", historyJson.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("volume").GetString());
    }

    [PostgreSqlFact]
    public async Task Accepted_volume_changes_are_coalesced_and_recalculated_under_the_service_subject()
    {
        var seed = await Prepare();
        var serviceSubject = await CreateServiceSubject(seed.Operator);
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        async Task<PeriodVolumeResponse> Edit(Guid revision, string version, string volume)
        {
            var replacement = new
            {
                meteringPointId = seed.Point, tariffZone = "total", period = new { from = From, to = To }, volume,
                unitId = seed.Unit, source = "manual", estimated = false, fileIds = Array.Empty<Guid>(), externalIds = Array.Empty<object>()
            };
            using var response = await Send(client, seed.Operator, $"/api/v1/period-volumes/{revision:D}/correct",
                new { replacement, reason = "Synthetic revision" }, Guid.NewGuid(), $"\"{version}\"");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PeriodVolumeResponse>())!;
        }
        var first = await Edit(seed.Volume, "1", "30");
        var last = await Edit(first.Id, first.Version, "40");
        Assert.Equal("accepted", last.State);

        using var worker = BuildWorker(serviceSubject);
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var scope = fixture.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
            while (!await db.Set<CalculationRunRow>().AnyAsync(x => x.TargetPointId == seed.Point && x.InputVersion != null, timeout.Token))
                await Task.Delay(100, timeout.Token);
            var run = await db.Set<CalculationRunRow>().SingleAsync(x => x.TargetPointId == seed.Point, timeout.Token);
            var job = await db.Set<BackgroundJobRow>().SingleAsync(x => x.Id == run.Id, timeout.Token);
            Assert.Equal(serviceSubject, job.SubjectId);
            Assert.Equal(From, run.From);
            Assert.Equal(To, run.To);
            Assert.Contains(run.Inputs, x => x.Type == "periodVolume" && x.RevisionId == last.Id);
            var line = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == run.Id, timeout.Token);
            Assert.Equal(40m, line.Volume);
            using var endpoint = await Send(client, seed.Observer, $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}");
            Assert.Equal(HttpStatusCode.OK, endpoint.StatusCode);
            using var json = JsonDocument.Parse(await endpoint.Content.ReadAsStringAsync());
            Assert.Equal("40", json.RootElement.GetProperty("items")[0].GetProperty("volume").GetString());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Publishing_and_retiring_an_open_ended_allocation_recalculates_without_losing_the_earlier_line()
    {
        var seed = await Prepare();
        var serviceSubject = await CreateServiceSubject(seed.Operator);
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(serviceSubject);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        async Task WaitForPublication(Guid? jobId, int count)
        {
            while (await db.Set<CalculationRunRow>().CountAsync(x => x.InputVersion != null &&
                       (jobId != null ? x.Id == jobId : x.TargetPointId == seed.Point), token) < count)
                await Task.Delay(100, token);
        }

        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Initial publication" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var initial = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
        await worker.StartAsync(token);
        try
        {
            await WaitForPublication(initial.Id, 1);
            var noon = From.AddHours(12);
            var ruleBody = new
            {
                meteringPointId = seed.Point, period = new { from = noon, to = (DateTimeOffset?)null }, method = "fixedShares",
                recipients = new[] { new { branchId = seed.Branch, spaceId = (Guid?)null, share = "1" } }, reason = "Set allocation at noon"
            };
            using var draft = await Send(client, seed.Operator, "/api/v1/allocation-rules", ruleBody, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Created, draft.StatusCode);
            var rule = (await draft.Content.ReadFromJsonAsync<AllocationResponse>(token))!;

            var pendingPath = $"/api/v1/allocation-rules/{rule.Id:D}";
            Assert.Empty(await db.Set<CalculationRunRow>().Where(x => x.TargetPointId == seed.Point).ToListAsync(token));
            var publishKey = Guid.NewGuid();
            var publishBody = new { reason = "Approve allocation" };
            using var publish = await Send(client, seed.Operator, pendingPath + "/publish", publishBody, publishKey, $"\"{rule.Version}\"");
            Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
            var published = (await publish.Content.ReadFromJsonAsync<AllocationResponse>(token))!;
            using var replay = await Send(client, seed.Operator, pendingPath + "/publish", publishBody, publishKey, $"\"{rule.Version}\"");
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

            await WaitForPublication(null, 1);
            var firstRun = await db.Set<CalculationRunRow>().AsNoTracking().SingleAsync(x => x.TargetPointId == seed.Point, token);
            Assert.Equal(From, firstRun.From);
            Assert.Equal(To, firstRun.To);
            var path = $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}";
            using (var response = await Send(client, seed.Observer, path))
            using (var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token)))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var items = json.RootElement.GetProperty("items").EnumerateArray().ToArray();
                Assert.Equal(2, items.Length);
                Assert.All(items, item => Assert.Equal("10", item.GetProperty("volume").GetString()));
            }
            var lines = await db.Set<ConsumptionLineRow>().Where(x => x.RunId == firstRun.Id).OrderBy(x => x.From).ToListAsync(token);
            Assert.Collection(lines,
                before => { Assert.Equal(noon, before.To); Assert.Null(before.AllocationRuleId); },
                after => { Assert.Equal(noon, after.From); Assert.Equal(published.Id, after.AllocationRuleId); });

            using var archive = await Send(client, seed.Operator, pendingPath + "/archive", new { reason = "Retire allocation" },
                Guid.NewGuid(), $"\"{published.Version}\"");
            Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
            await WaitForPublication(null, 2);
            using var current = await Send(client, seed.Observer, path);
            Assert.Equal(HttpStatusCode.OK, current.StatusCode);
            using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync(token));
            Assert.Equal(20m, currentJson.RootElement.GetProperty("items").EnumerateArray()
                .Sum(item => decimal.Parse(item.GetProperty("volume").GetString()!, System.Globalization.CultureInfo.InvariantCulture)));
            var last = await db.Set<CalculationRunRow>().Where(x => x.TargetPointId == seed.Point)
                .OrderByDescending(x => x.PublicationSequence).FirstAsync(token);
            Assert.Equal(2, await db.Set<CalculationRunRow>().CountAsync(x => x.TargetPointId == seed.Point, token));
            Assert.All(await db.Set<ConsumptionLineRow>().Where(x => x.RunId == last.Id).ToListAsync(token),
                line => Assert.Null(line.AllocationRuleId));
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Tariff_assignment_lifecycle_republishes_only_the_changed_zone()
    {
        var seed = await Prepare();
        var serviceSubject = await CreateServiceSubject(seed.Operator);
        var originalTariff = new Tariff(Guid.NewGuid(), "Night", [new(seed.Resource, seed.Unit, "night", 7, VatMode.Exempt, 0)], true);
        var replacementTariff = new Tariff(Guid.NewGuid(), "Night corrected", [new(seed.Resource, seed.Unit, "night", 9, VatMode.Exempt, 0)], true);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var at = DateTimeOffset.UtcNow;
        var context = new ChangeContext(seed.Operator, at, 1, "Add second tariff zone");
        var tariffRepository = scope.ServiceProvider.GetRequiredService<IAggregateRepository<Tariff>>();
        tariffRepository.Add(originalTariff, context);
        tariffRepository.Add(replacementTariff, context);
        scope.ServiceProvider.GetRequiredService<IAggregateRepository<PeriodObservation>>().Add(
            new(Guid.NewGuid(), seed.Point, seed.Unit, PeriodObservationKind.ResourceVolume, new(From, To), 12,
                ObservationSource.Manual, false, false, seed.Operator, at, "night"), context);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();

        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(serviceSubject);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Initial publication" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var manual = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
        var noon = From.AddHours(12);
        var evening = From.AddHours(18);
        object Body(Guid tariff, DateTimeOffset from) => new
        {
            meteringPointId = seed.Point, tariffId = tariff, period = new { from, to = (DateTimeOffset?)null }, reason = "Night assignment"
        };
        const string assignments = "/api/v1/tariff-assignments";
        await worker.StartAsync(token);
        try
        {
            var initial = await WaitForPublicationAsync(db, seed.Point, manual.Id, 0, token);
            var unchanged = await db.Set<ConsumptionLineRow>().AsNoTracking()
                .SingleAsync(x => x.RunId == initial.Id && x.Zone == "total", token);
            Assert.Equal(100m, unchanged.Net);

            using var create = await Send(client, seed.Operator, assignments, Body(originalTariff.Id, noon), Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var created = (await create.Content.ReadFromJsonAsync<TariffAssignmentResponse>(token))!;
            var createdRun = await WaitForPublicationAsync(db, seed.Point, null, 0, token);
            Assert.Equal(new[] { "night" }, createdRun.TargetZones);
            Assert.Equal(From, createdRun.From);
            Assert.Equal(To, createdRun.To);
            var createdLines = await db.Set<ConsumptionLineRow>().AsNoTracking().Where(x => x.RunId == createdRun.Id)
                .OrderBy(x => x.From).ToListAsync(token);
            Assert.Collection(createdLines, former => Assert.Null(former.Net), current => Assert.Equal(42m, current.Net));
            Assert.All(createdLines, line => Assert.Equal("night", line.Zone));

            using var correct = await Send(client, seed.Operator, $"{assignments}/{created.Id:D}/correct",
                new { replacement = Body(replacementTariff.Id, evening), reason = "Correct the evening rate" }, Guid.NewGuid(), $"\"{created.Version}\"");
            Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
            var corrected = (await correct.Content.ReadFromJsonAsync<TariffAssignmentResponse>(token))!;
            var correctedRun = await WaitForPublicationAsync(db, seed.Point, null, createdRun.PublicationSequence!.Value, token);
            Assert.Equal(noon, correctedRun.From);
            var correctedLines = await db.Set<ConsumptionLineRow>().AsNoTracking().Where(x => x.RunId == correctedRun.Id)
                .OrderBy(x => x.From).ToListAsync(token);
            Assert.Collection(correctedLines, former => Assert.Equal(21m, former.Net), current => Assert.Equal(27m, current.Net));

            using var archive = await Send(client, seed.Operator, $"{assignments}/{corrected.Id:D}/archive",
                new { reason = "Retire corrected assignment" }, Guid.NewGuid(), $"\"{corrected.Version}\"");
            Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
            var archivedRun = await WaitForPublicationAsync(db, seed.Point, null, correctedRun.PublicationSequence!.Value, token);
            Assert.Equal(evening, archivedRun.From);
            var archivedLine = await db.Set<ConsumptionLineRow>().AsNoTracking().SingleAsync(x => x.RunId == archivedRun.Id, token);
            Assert.Null(archivedLine.Net);

            using var response = await Send(client, seed.Observer, $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var lines = json.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(4, lines.Length);
            Assert.Contains(lines, line => line.GetProperty("id").GetGuid() == unchanged.Id);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Changing_the_primary_source_republishes_only_data_supported_by_the_new_timeline()
    {
        var seed = await Prepare();
        var serviceSubject = await CreateServiceSubject(seed.Operator);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(serviceSubject);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;

        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Initial publication" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var manual = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
        await worker.StartAsync(token);
        try
        {
            var initial = await WaitForPublicationAsync(db, seed.Point, manual.Id, 0, token);
            var noon = From.AddHours(12);
            var sourcePath = $"/api/v1/metering-points/{seed.Point:D}/source-rules";
            var change = new
            {
                period = new { from = noon, to = (DateTimeOffset?)null }, source = "registers", reason = "Change observation source"
            };
            var key = Guid.NewGuid();
            using var replace = await Send(client, seed.Operator, sourcePath, change, key, "\"1\"");
            Assert.Equal(HttpStatusCode.Created, replace.StatusCode);
            using var replay = await Send(client, seed.Operator, sourcePath, change, key, "\"1\"");
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);

            var updated = await WaitForPublicationAsync(db, seed.Point, null, initial.PublicationSequence!.Value, token);
            Assert.Null(updated.TargetZones);
            Assert.Equal(From, updated.From);
            Assert.Equal(To, updated.To);
            var line = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == updated.Id, token);
            Assert.Equal(noon, line.To);
            Assert.Equal(10m, line.Volume);
            Assert.Contains(updated.Coverage, quality => quality.CoveredTicks == TimeSpan.FromHours(12).Ticks);
            Assert.Equal(1, await db.Set<CalculationRunRow>().CountAsync(x => x.TargetPointId == seed.Point, token));

            var path = $"/api/v1/consumption-lines?meteringPointId={seed.Point:D}";
            using var current = await Send(client, seed.Observer, path);
            Assert.Equal(HttpStatusCode.OK, current.StatusCode);
            using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync(token));
            Assert.Equal("10", currentJson.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("volume").GetString());
            using var history = await Send(client, seed.Observer, path + "&inputVersion=" + initial.InputVersion);
            Assert.Equal(HttpStatusCode.OK, history.StatusCode);
            using var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync(token));
            Assert.Equal("20", historyJson.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("volume").GetString());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Register_reset_coefficient_and_final_reading_recalculate_their_measurement_intervals()
    {
        var noon = From.AddHours(12);
        var seed = await Prepare(PrimarySource.CumulativeReadings, noon);
        var subject = await CreateServiceSubject(seed.Operator);
        var evening = From.AddHours(18);
        var removedAt = To.AddHours(2);
        await using var scope = fixture.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<EnergoDbContext>();
        var at = DateTimeOffset.UtcNow;
        var meter = new Meter(Guid.NewGuid(), Guid.NewGuid().ToString("N"), seed.Resource, "Synthetic", "Model", null, []);
        var register = Guid.NewGuid();
        var installation = new Installation(Guid.NewGuid(), meter.Id, seed.Point, From, 1,
            new Dictionary<Guid, decimal> { [register] = 0 }, [new(register, "total", null, "Register", seed.Unit)]);
        var context = new ChangeContext(seed.Operator, at, 1, "Set up cumulative readings");
        services.GetRequiredService<IAggregateRepository<Meter>>().Add(meter, context);
        services.GetRequiredService<IAggregateRepository<Installation>>().Add(installation, context);
        var readings = services.GetRequiredService<IAggregateRepository<Reading>>();
        foreach (var (date, value) in new[] { (From, 0m), (noon, 10m), (To, 20m) })
            readings.Add(new(Guid.NewGuid(), installation.Id, register, date, installation.Period, value,
                ObservationSource.Manual, seed.Operator, at, false), context);
        await services.GetRequiredService<IUnitOfWork>().CommitAsync();

        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(subject);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Initial publication" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var manual = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
        var path = $"/api/v1/installations/{installation.Id:D}";
        await worker.StartAsync(token);
        try
        {
            var initial = await WaitForPublicationAsync(db, seed.Point, manual.Id, 0, token);
            using var reset = await Send(client, seed.Operator, path + "/register-events", new
            {
                registerId = register, occurredAt = noon, kind = "reset", before = "17", after = "0", rolloverCount = 0,
                reason = "Register reset at the observation boundary"
            }, Guid.NewGuid(), "\"1\"");
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            var resetRun = await WaitForPublicationAsync(db, seed.Point, null, initial.PublicationSequence!.Value, token);
            Assert.Equal(From, resetRun.From);
            Assert.Equal(noon, resetRun.To);
            var resetLine = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == resetRun.Id, token);
            Assert.Equal(17, resetLine.Volume);

            using var coefficient = await Send(client, seed.Operator, path + "/coefficients",
                new { effectiveAt = evening, coefficient = "2", reason = "Set the coefficient for the last six hours" },
                Guid.NewGuid(), reset.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, coefficient.StatusCode);
            var coefficientRun = await WaitForPublicationAsync(db, seed.Point, null, resetRun.PublicationSequence!.Value, token);
            Assert.Equal(noon, coefficientRun.From);
            Assert.Equal(To, coefficientRun.To);
            var changed = await db.Set<ConsumptionLineRow>().Where(x => x.RunId == coefficientRun.Id).OrderBy(x => x.From).ToListAsync(token);
            Assert.Collection(changed, earlier => Assert.Equal(5, earlier.Volume), later => Assert.Equal(10, later.Volume));

            using var remove = await Send(client, seed.Operator, path + "/remove",
                new { removedAt, finalValues = new[] { new { registerId = register, value = "25" } }, reason = "Close installation" },
                Guid.NewGuid(), coefficient.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
            var removed = await WaitForPublicationAsync(db, seed.Point, null, coefficientRun.PublicationSequence!.Value, token);
            Assert.Equal(To, removed.From);
            Assert.Equal(removedAt, removed.To);
            var final = await db.Set<ConsumptionLineRow>().SingleAsync(x => x.RunId == removed.Id, token);
            Assert.Equal(10, final.Volume);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Removal_rejects_a_decreasing_final_reading_atomically_but_allows_an_explicit_reset()
    {
        var seed = await Prepare(PrimarySource.CumulativeReadings);
        var register = Guid.NewGuid();
        var meter = new Meter(Guid.NewGuid(), Guid.NewGuid().ToString("N"), seed.Resource, "Synthetic", "Model", null, []);
        var installation = new Installation(Guid.NewGuid(), meter.Id, seed.Point, From, 1,
            new Dictionary<Guid, decimal> { [register] = 100 }, [new(register, "total", null, "Register", seed.Unit)]);
        await using (var setup = fixture.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            var context = new ChangeContext(seed.Operator, DateTimeOffset.UtcNow, 1, "Removal regression setup");
            services.GetRequiredService<IAggregateRepository<Meter>>().Add(meter, context);
            services.GetRequiredService<IAggregateRepository<Installation>>().Add(installation, context);
            foreach (var (time, value) in new[] { (From, 100m), (From.AddHours(12), 200m) })
                services.GetRequiredService<IAggregateRepository<Reading>>().Add(new(Guid.NewGuid(), installation.Id,
                    register, time, installation.Period, value, ObservationSource.Manual, seed.Operator, context.At, false), context);
            await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        var path = $"/api/v1/installations/{installation.Id:D}";
        using var invalid = await Send(client, seed.Operator, path + "/remove",
            new { removedAt = To, finalValues = new[] { new { registerId = register, value = "150" } }, reason = "Invalid decrease" },
            Guid.NewGuid(), "\"1\"");
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        using var error = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
        Assert.Equal("invalidReadingChain", error.RootElement.GetProperty("code").GetString());
        await using (var verify = fixture.Services.CreateAsyncScope())
        {
            var db = verify.ServiceProvider.GetRequiredService<EnergoDbContext>();
            var stored = await db.Set<InstallationRow>().AsNoTracking().SingleAsync(x => x.Id == installation.Id);
            Assert.Null(stored.EffectiveTo);
            Assert.Equal(1, stored.Version);
            Assert.Equal(2, await db.Set<ReadingRow>().CountAsync(x => x.InstallationId == installation.Id));
        }
        using var reset = await Send(client, seed.Operator, path + "/register-events", new
        {
            registerId = register, occurredAt = From.AddHours(18), kind = "reset", before = "200", after = "0",
            rolloverCount = 0, reason = "Documented reset"
        }, Guid.NewGuid(), "\"1\"");
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        using var valid = await Send(client, seed.Operator, path + "/remove",
            new { removedAt = To, finalValues = new[] { new { registerId = register, value = "25" } }, reason = "Valid closing value" },
            Guid.NewGuid(), reset.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
    }

    private static async Task<CalculationRunRow> WaitForPublicationAsync(EnergoDbContext db, Guid point, Guid? manualJob,
        long previousSequence, CancellationToken cancellationToken)
    {
        while (true)
        {
            var published = await db.Set<CalculationRunRow>().AsNoTracking()
                .Where(x => (manualJob != null ? x.Id == manualJob : x.TargetPointId == point) && x.PublicationSequence > previousSequence)
                .OrderByDescending(x => x.PublicationSequence).FirstOrDefaultAsync(cancellationToken);
            if (published is not null) return published;
            await Task.Delay(100, cancellationToken);
        }
    }

    [PostgreSqlFact]
    public async Task Branch_and_space_area_changes_recalculate_only_their_published_area_allocations()
    {
        var seed = await Prepare();
        var subject = await CreateServiceSubject(seed.Operator);
        var point = Guid.NewGuid();
        var otherBranch = Guid.NewGuid();
        var room = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        var context = new ChangeContext(seed.Operator, at, 1, "Set up shared metering point");
        await using var scope = fixture.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<EnergoDbContext>();
        var branches = services.GetRequiredService<IAggregateRepository<Branch>>();
        var branch = (await branches.FindAsync(seed.Branch))!;
        var parameters = branch.Parameters.At(From);
        var lifetime = new EffectivePeriod(From, null);
        branches.Add(new(otherBranch, otherBranch.ToString("N"), "Other branch", branch.Address, branch.TypeId, 1,
            lifetime, parameters, []), context);
        services.GetRequiredService<IAggregateRepository<RoleAssignment>>()
            .Add(new(Guid.NewGuid(), seed.Operator, Role.RegionalManager, AccessScope.Branches([seed.Branch, otherBranch])), context);
        services.GetRequiredService<IAggregateRepository<Space>>().Add(new(room, otherBranch, "Room", 1, lifetime, 100), context);
        services.GetRequiredService<ISpaceHistoryStore>().StageInitial(room, lifetime, 100, at);
        services.GetRequiredService<IAggregateRepository<MeteringPoint>>().Add(new(point, seed.Resource, null, PointPurpose.Independent,
            [seed.Branch, otherBranch], lifetime, PrimarySource.PeriodVolumes, "Shared point", seed.Unit, new Dictionary<Guid, FieldValue>()), context);
        services.GetRequiredService<IAggregateRepository<PeriodObservation>>().Add(new(Guid.NewGuid(), point, seed.Unit,
            PeriodObservationKind.ResourceVolume, new(From, To), 80, ObservationSource.Manual, false, false, seed.Operator, at, "total"), context);
        var allocations = services.GetRequiredService<IAggregateRepository<AllocationRule>>();
        var byArea = new AllocationRule(Guid.NewGuid(), point, lifetime, AllocationMethod.HistoricalArea,
            [new(seed.Branch, seed.Branch, null, 100), new(room, otherBranch, room, 100)]);
        var fixedShares = new AllocationRule(Guid.NewGuid(), seed.Point, lifetime, AllocationMethod.FixedShares,
            [new(seed.Branch, seed.Branch, null, 1)]);
        foreach (var allocation in new[] { byArea, fixedShares })
        {
            allocations.Add(allocation, context);
            allocation.Publish(context);
        }
        await services.GetRequiredService<IUnitOfWork>().CommitAsync();

        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(subject);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        var noon = From.AddHours(12);
        var period = new { from = noon, to = (DateTimeOffset?)null };
        await worker.StartAsync(token);
        try
        {
            using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs", new
            {
                branchIds = new[] { seed.Branch, otherBranch }, period = new { from = From, to = To }, reason = "Initial publication"
            }, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
            var manual = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
            var original = await WaitForPublicationAsync(db, point, manual.Id, 0, token);
            var before = await db.Set<ConsumptionLineRow>().Where(x => x.RunId == original.Id && x.PointId == point).ToListAsync(token);
            Assert.Equal(2, before.Count);
            Assert.All(before, line => Assert.Equal(40m, line.Volume));

            using var branchChange = await Send(client, seed.Operator, $"/api/v1/branches/{seed.Branch:D}/history", new
            {
                period, regionId = parameters.RegionId, area = "300", timezone = "UTC", reason = "Correct branch area",
                openingHours = new { weekly = Array.Empty<object>(), exceptions = Array.Empty<object>() }
            }, Guid.NewGuid(), "\"1\"");
            Assert.Equal(HttpStatusCode.Created, branchChange.StatusCode);
            var branchRun = await WaitForPublicationAsync(db, point, null, original.PublicationSequence!.Value, token);
            var lines = await db.Set<ConsumptionLineRow>().Where(x => x.RunId == branchRun.Id).ToListAsync(token);
            Assert.Equal(4, lines.Count);
            Assert.Equal(30m, lines.Single(x => x.BranchId == seed.Branch && x.From == noon).Volume);
            Assert.Equal(10m, lines.Single(x => x.BranchId == otherBranch && x.From == noon).Volume);
            Assert.All(lines.Where(x => x.From == From), line => Assert.Equal(20m, line.Volume));

            using var roomChange = await Send(client, seed.Operator, $"/api/v1/spaces/{room:D}/history",
                new { period, area = "300", reason = "Correct room area" }, Guid.NewGuid(), "\"1\"");
            Assert.Equal(HttpStatusCode.Created, roomChange.StatusCode);
            var roomRun = await WaitForPublicationAsync(db, point, null, branchRun.PublicationSequence!.Value, token);
            Assert.Equal(noon, roomRun.From);
            var updated = await db.Set<ConsumptionLineRow>().Where(x => x.RunId == roomRun.Id).ToListAsync(token);
            Assert.Equal(2, updated.Count);
            Assert.All(updated, line => Assert.Equal(20m, line.Volume));
            Assert.False(await db.Set<CalculationRunRow>().AnyAsync(x => x.TargetPointId == seed.Point, token));
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    private async Task<Guid> CreateServiceSubject(Guid actor)
    {
        var subject = Guid.NewGuid();
        await using var scope = fixture.Services.CreateAsyncScope();
        var providers = scope.ServiceProvider;
        providers.GetRequiredService<EnergoDbContext>().Users.Add(new AppUser
        {
            Id = subject, UserName = subject.ToString(), Email = $"{subject:N}@example.invalid",
            DisplayName = "Calculation service", IsService = true, SecurityStamp = Guid.NewGuid().ToString()
        });
        providers.GetRequiredService<IAggregateRepository<RoleAssignment>>()
            .Add(new(Guid.NewGuid(), subject, Role.Operations, AccessScope.Network()),
                new(actor, DateTimeOffset.UtcNow, 1, "Calculation service scope"));
        await providers.GetRequiredService<IUnitOfWork>().CommitAsync();
        return subject;
    }

    private static IHost BuildWorker(Guid serviceSubject)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddInfrastructure(Connection());
        builder.Services.AddCalculationWorker(serviceSubject);
        return builder.Build();
    }

    [PostgreSqlFact]
    public async Task Anomalies_keep_distinct_resources_and_workflow_history_for_the_same_publication()
    {
        var seed = await Prepare();
        var outsider = await Prepare();
        await using var setup = fixture.Services.CreateAsyncScope();
        var services = setup.ServiceProvider;
        var db = services.GetRequiredService<EnergoDbContext>();
        var otherResource = Guid.NewGuid();
        var point = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        var context = new ChangeContext(seed.Operator, at, 1, "Prepare second resource");
        var unit = (await services.GetRequiredService<IAggregateRepository<UnitDefinition>>().FindAsync(seed.Unit))!;
        services.GetRequiredService<IAggregateRepository<ResourceDefinition>>()
            .Add(new(otherResource, otherResource.ToString("N"), "Secondary resource", unit.Conversion), context);
        services.GetRequiredService<IAggregateRepository<MeteringPoint>>()
            .Add(new(point, otherResource, null, PointPurpose.Independent, [seed.Branch], new(From, null), PrimarySource.PeriodVolumes,
                "Secondary point", seed.Unit, new Dictionary<Guid, FieldValue>()), context);
        services.GetRequiredService<IAggregateRepository<PeriodObservation>>()
            .Add(new(Guid.NewGuid(), point, seed.Unit, PeriodObservationKind.ResourceVolume, new(From, To), 40,
                ObservationSource.Manual, false, false, seed.Operator, at, "total"), context);
        await services.GetRequiredService<IUnitOfWork>().CommitAsync();

        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var worker = BuildWorker(Guid.NewGuid());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = timeout.Token;
        using var createRule = await Send(client, seed.Operator, "/api/v1/anomaly-rules",
            new AnomalyRuleRequest("Shared threshold", "spike", null, new("branches", null, [seed.Branch]), "1.5", 3, true), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, createRule.StatusCode);
        var rule = (await createRule.Content.ReadFromJsonAsync<AnomalyRuleResponse>(token))!;
        using var start = await Send(client, seed.Operator, "/api/v1/calculation-runs",
            new { branchIds = new[] { seed.Branch }, period = new { from = From, to = To }, reason = "Publish findings sources" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var manual = (await start.Content.ReadFromJsonAsync<CalculationJobResponse>(token))!;
        await worker.StartAsync(token);
        try
        {
            var run = await WaitForPublicationAsync(db, seed.Point, manual.Id, 0, token);
            var rows = JsonSerializer.Deserialize<CalculationAnalysis>(run.AnalysisJson!)!.Rows;
            Assert.Equal(2, rows.Length);
            var evaluation = new AnomalyEvaluation(AnomalyVerdict.Detected, 7m, "Published consumption exceeds the baseline.");
            Anomaly Finding(CalculationAnalysisRow row)
            {
                var metric = row.Consumption;
                return Anomaly.FromPublishedCalculation(Guid.NewGuid(), row.BranchId, rule.Id, run.Id, row.ResourceId,
                    new(row.From, row.To), "spike", evaluation, new(metric.Value, metric.Unit, metric.Reason,
                        metric.Quality.Coverage, metric.Quality.EstimatedShare, metric.Quality.MissingReasons,
                        metric.Quality.InputVersion, metric.Quality.AlgorithmVersion, metric.Quality.CalculatedAt));
            }
            var findings = rows.Select(Finding).ToArray();
            var change = new ChangeContext(seed.Operator, DateTimeOffset.UtcNow, 1, "Record detected anomalies");
            await using (var journal = fixture.Services.CreateAsyncScope())
            {
                var repository = journal.ServiceProvider.GetRequiredService<IAggregateRepository<Anomaly>>();
                foreach (var finding in findings) repository.Add(finding, change);
                await journal.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(token);
            }
            await using (var duplicate = fixture.Services.CreateAsyncScope())
            {
                duplicate.ServiceProvider.GetRequiredService<IAggregateRepository<Anomaly>>().Add(Finding(rows[0]), change);
                var failure = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    duplicate.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(token));
                Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation,
                    Assert.IsType<Npgsql.PostgresException>(failure.InnerException).SqlState);
            }

            const string route = "/api/v1/anomalies";
            var id = findings[0].Id;
            var path = $"{route}/{id:D}";
            using var invisible = await Send(client, outsider.Operator, path);
            Assert.Equal(HttpStatusCode.NotFound, invisible.StatusCode);
            using var list = await Send(client, seed.Observer, route + $"?branchId={seed.Branch:D}");
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var listing = JsonDocument.Parse(await list.Content.ReadAsStringAsync(token));
            Assert.Equal(2, listing.RootElement.GetProperty("items").GetArrayLength());
            using var get = await Send(client, seed.Observer, path);
            Assert.Equal(HttpStatusCode.OK, get.StatusCode);
            using var view = JsonDocument.Parse(await get.Content.ReadAsStringAsync(token));
            Assert.Equal("warning", view.RootElement.GetProperty("severity").GetString());
            Assert.Equal(rule.Id, view.RootElement.GetProperty("ruleId").GetGuid());
            Assert.Equal(run.InputVersion, view.RootElement.GetProperty("metric").GetProperty("quality").GetProperty("inputVersion").GetString());

            var reason = new { reason = "Check energy consumption at the branch" };
            var acknowledgeKey = Guid.NewGuid();
            using var denied = await Send(client, seed.Observer, path + "/acknowledge", reason, acknowledgeKey, get.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            using var acknowledged = await Send(client, seed.Operator, path + "/acknowledge", reason, acknowledgeKey, get.Headers.ETag.Tag);
            Assert.Equal(HttpStatusCode.OK, acknowledged.StatusCode);
            using var repeat = await Send(client, seed.Operator, path + "/acknowledge", reason, acknowledgeKey, get.Headers.ETag.Tag);
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
            using var resolve = await Send(client, seed.Operator, path + "/resolve", new { reason = "Inspection completed" },
                Guid.NewGuid(), acknowledged.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, resolve.StatusCode);
            using var resolved = JsonDocument.Parse(await resolve.Content.ReadAsStringAsync(token));
            Assert.Equal("resolved", resolved.RootElement.GetProperty("status").GetString());
            Assert.Equal("\"3\"", resolve.Headers.ETag?.Tag);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [PostgreSqlFact]
    public async Task Employee_reads_live_scoped_analytics_without_own_jobs_and_cannot_query_other_branch()
    {
        var seed=await Prepare();var other=await Prepare();
        await using var factory=new Factory();using var client=factory.CreateClient();
        object Query(Guid branch)=>new{branchIds=new[]{branch},regionId=(Guid?)null,resourceIds=new[]{seed.Resource},period=new{from=From,to=To},granularity="month",groupBy="branch",comparisonPeriod=(object?)null,includeEstimated=true};
        using var response=await Send(client,seed.Observer,"/api/v1/analytics/overview",Query(seed.Branch));
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        var result=await response.Content.ReadFromJsonAsync<JsonElement>();var row=Assert.Single(result.GetProperty("rows").EnumerateArray());
        Assert.Equal(seed.Branch,row.GetProperty("branchId").GetGuid());Assert.Equal("20",row.GetProperty("consumption").GetProperty("value").GetString());Assert.Equal("100",row.GetProperty("cost").GetProperty("value").GetString());Assert.Equal("0.2",row.GetProperty("perSquareMeter").GetProperty("value").GetString());Assert.Equal("2",row.GetProperty("perVisitor").GetProperty("value").GetString());
        using var denied=await Send(client,seed.Observer,"/api/v1/analytics/overview",Query(other.Branch));Assert.Equal(HttpStatusCode.NotFound,denied.StatusCode);
    }

    private async Task<(Guid Branch, Guid Point, Guid Volume, Guid Operator, Guid Observer, Guid Unit, Guid Resource)> Prepare(
        PrimarySource source = PrimarySource.PeriodVolumes, DateTimeOffset? tariffEnd = null)
    {
        await using var setup = fixture.Services.CreateAsyncScope();
        var services = setup.ServiceProvider;
        var db = services.GetRequiredService<EnergoDbContext>();
        var actor = Guid.NewGuid();
        var observer = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var point = Guid.NewGuid();
        var volume = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        foreach (var id in new[] { actor, observer })
            db.Users.Add(new AppUser { Id = id, UserName = id.ToString(), Email = $"{id:N}@example.invalid",
                DisplayName = "Synthetic", SecurityStamp = Guid.NewGuid().ToString() });
        void Add<T>(T aggregate) where T : AggregateRoot => services.GetRequiredService<IAggregateRepository<T>>()
            .Add(aggregate, new(actor, at, 1, "Synthetic calculation setup"));
        var region = new Region(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Synthetic region");
        var catalog = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Objects", CatalogKind.ObjectTypes);
        var type = new CatalogItem(Guid.NewGuid(), catalog.Id, "branch", "Branch");
        Add(region);
        Add(catalog);
        Add(type);
        Add(new Branch(branch, branch.ToString("N"), "Calculation branch", new("123456", "Region", "City", "Street", "1"), type.Id,
            1, new(From, null), new(region.Id, 100, "UTC", []), []));
        Add(new RoleAssignment(Guid.NewGuid(), actor, Role.Operations, AccessScope.Branches([branch])));
        Add(new RoleAssignment(Guid.NewGuid(), observer, Role.Employee, AccessScope.Branches([branch])));
        var unit = new UnitDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Test energy unit", Dimension.Energy, 1);
        var resource = new ResourceDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Energy", unit.Conversion);
        Add(unit);
        Add(resource);
        Add(new MeteringPoint(point, resource.Id, null, PointPurpose.Independent, [branch], new(From, null), source,
            "Point", unit.Id, new Dictionary<Guid, FieldValue>()));
        services.GetRequiredService<ISourceRuleStore>().StageInitial(point, new(From, null), source, at);
        Add(new PeriodObservation(volume, point, unit.Id, PeriodObservationKind.ResourceVolume, new(From, To), 20,
            ObservationSource.Manual, false, false, actor, at, "total"));
        Add(new Attendance(Guid.NewGuid(), branch, new(From, To), 10, "manual", false, actor, at, []));
        var tariff = new Tariff(Guid.NewGuid(), "Price", [new(resource.Id, unit.Id, "total", 5, VatMode.Exempt, 0)], published: true);
        Add(tariff);
        Add(new TariffAssignmentRevision(new(Guid.NewGuid(), point, tariff.Id, resource.Id, "total", new(From, tariffEnd ?? To)), "Test rate"));
        await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        return (branch, point, volume, actor, observer, unit.Id, resource.Id);
    }

    internal static async Task<HttpResponseMessage> Send(HttpClient client, Guid actor, string path, object? body = null,
        Guid? key = null, string? version = null)
    {
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
        request.Headers.Add("X-Calculation-Test-Actor", actor.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        if (key is { } id) request.Headers.Add("Idempotency-Key", id.ToString("D"));
        if (version is not null) request.Headers.Add("If-Match", version);
        return await client.SendAsync(request);
    }

    private static string Connection() => Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE")!;

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Guid.TryParse(Request.Headers["X-Calculation-Test-Actor"], out var actor))
                return Task.FromResult(AuthenticateResult.NoResult());
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString("D"))], Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new(principal, Scheme.Name)));
        }
    }

    internal sealed class Factory(ReadingIncreaseThresholdFixture? threshold = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing").UseSetting("ConnectionStrings:Database", Connection())
                .UseSetting("Jwt:SigningKey", "synthetic-calculation-test-signing-key-32-bytes");
            if (threshold is not null)
                builder.UseSetting("Metering:PublishedReadingThresholds:0:ResourceId", threshold.ResourceId.ToString("D"))
                    .UseSetting("Metering:PublishedReadingThresholds:0:Zone", threshold.Zone)
                    .UseSetting("Metering:PublishedReadingThresholds:0:UnitId", threshold.UnitId.ToString("D"))
                    .UseSetting("Metering:PublishedReadingThresholds:0:Limit", threshold.Limit);
            builder.ConfigureTestServices(services => services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "CalculationTest";
                options.DefaultChallengeScheme = "CalculationTest";
            }).AddScheme<AuthenticationSchemeOptions, TestAuthentication>("CalculationTest", _ => { }));
        }
    }
}

internal sealed record ReadingIncreaseThresholdFixture(Guid ResourceId, string Zone, Guid UnitId, string Limit);
