using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Energo.Api.Tests.CalculationRunHttpTests;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class ReadingThresholdHttpTests(PostgreSqlFixture fixture)
{
    [PostgreSqlFact]
    public async Task Published_limit_checks_both_neighbors_and_only_a_different_user_can_confirm_a_physical_excess()
    {
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var author = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var installationId = Guid.NewGuid();
        var registerId = Guid.NewGuid();
        var otherRegisterId = Guid.NewGuid();
        var resourceId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        await using (var setup = fixture.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            var db = services.GetRequiredService<EnergoDbContext>();
            foreach (var id in new[] { author, reviewer })
                db.Users.Add(new AppUser { Id = id, UserName = id.ToString(), Email = $"{id:N}@example.invalid",
                    DisplayName = "Synthetic", SecurityStamp = Guid.NewGuid().ToString() });
            void Add<T>(T aggregate) where T : AggregateRoot => services.GetRequiredService<IAggregateRepository<T>>()
                .Add(aggregate, new(author, at, 1, "Synthetic threshold setup"));
            var region = new Region(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Region");
            var catalog = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Objects", CatalogKind.ObjectTypes);
            var branchType = new CatalogItem(Guid.NewGuid(), catalog.Id, "branch", "Branch");
            Add(region);
            Add(catalog);
            Add(branchType);
            Add(new Branch(branchId, branchId.ToString("N"), "Branch", new("123456", "Region", "City", "Street", "1"),
                branchType.Id, 1, new(at, null), new(region.Id, 100, "UTC", []), []));
            Add(new RoleAssignment(Guid.NewGuid(), author, Role.Operations, AccessScope.Branches([branchId])));
            Add(new RoleAssignment(Guid.NewGuid(), reviewer, Role.Operations, AccessScope.Branches([branchId])));
            var unit = new UnitDefinition(unitId, unitId.ToString("N"), "Unit", Dimension.Energy, 1);
            Add(unit);
            Add(new ResourceDefinition(resourceId, resourceId.ToString("N"), "Resource", unit.Conversion));
            var point = new MeteringPoint(Guid.NewGuid(), resourceId, null, PointPurpose.Independent, [branchId],
                new(at, null), PrimarySource.CumulativeReadings, "Point", unitId, new Dictionary<Guid, FieldValue>());
            var meter = new Meter(Guid.NewGuid(), Guid.NewGuid().ToString("N"), resourceId, "Synthetic", "Model", null, []);
            Add(point);
            Add(meter);
            var installation = new Installation(installationId, meter.Id, point.Id, at, 2,
                new Dictionary<Guid, decimal> { [registerId] = 100, [otherRegisterId] = 100 },
                [new(registerId, "day", null, "Day register", unitId), new(otherRegisterId, "night", null, "Night register", unitId)]);
            Add(installation);
            foreach (var id in new[] { registerId, otherRegisterId })
                Add(new Reading(Guid.NewGuid(), installationId, id, at, installation.Period, 100, ObservationSource.Manual, author, at, false));
            await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        }

        await using var factory = new Factory(new(resourceId, "day", unitId, "50"));
        using var client = factory.CreateClient();
        async Task<ReadingResponse> Read(Guid register, int day, string value)
        {
            var body = new { installationId, registerId = register, measuredAt = at.AddDays(day), value,
                source = "manual", sourceReference = (string?)null, fileIds = Array.Empty<Guid>(), externalIds = Array.Empty<object>() };
            using var response = await Send(client, author, "/api/v1/readings", body, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ReadingResponse>())!;
        }
        Task<HttpResponseMessage> Confirm(Guid person, ReadingResponse reading) =>
            Send(client, person, $"/api/v1/readings/{reading.Id:D}/decide",
                new { decision = "confirm", reason = "Reviewed" }, Guid.NewGuid(), $"\"{reading.Version}\"");

        var boundary = await Read(registerId, 1, "150");
        Assert.Equal("accepted", boundary.State);
        var excess = await Read(registerId, 3, "260");
        Assert.Equal("pendingConfirmation", excess.State);
        using var self = await Confirm(author, excess);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        using (var error = JsonDocument.Parse(await self.Content.ReadAsStringAsync()))
            Assert.Equal("differentActorRequired", error.RootElement.GetProperty("code").GetString());
        using var accepted = await Confirm(reviewer, excess);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("accepted", (await accepted.Content.ReadFromJsonAsync<ReadingResponse>())!.State);

        var beforeRightNeighbor = await Read(registerId, 2, "185");
        Assert.Equal("pendingConfirmation", beforeRightNeighbor.State);
        var unrelatedZone = await Read(otherRegisterId, 3, "260");
        Assert.Equal("accepted", unrelatedZone.State);
        using var correction = await Send(client, author, $"/api/v1/readings/{boundary.Id:D}/correct",
            new { measuredAt = at.AddDays(1), value = "155", reason = "Rechecked", fileIds = Array.Empty<Guid>() },
            Guid.NewGuid(), $"\"{boundary.Version}\"");
        Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
        Assert.Equal("pendingConfirmation", (await correction.Content.ReadFromJsonAsync<ReadingResponse>())!.State);
        using var previous = await Send(client, author, $"/api/v1/readings/{boundary.Id:D}");
        Assert.Equal("accepted", (await previous.Content.ReadFromJsonAsync<ReadingResponse>())!.State);

        var negative = await Read(registerId, 4, "250");
        Assert.Equal("pendingConfirmation", negative.State);
        using var rejected = await Confirm(reviewer, negative);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.Equal("invalidReadingChain", problem.RootElement.GetProperty("code").GetString());
        await using var snapshot = fixture.Services.CreateAsyncScope();
        var persisted = snapshot.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var payloads = await persisted.OutboxMessages.Where(x => x.Type == CalculationInvalidations.EventType)
            .Select(x => x.Payload).ToListAsync();
        var invalidations = payloads.Select(x => JsonSerializer.Deserialize<CalculationInputChange>(x)!)
            .Where(x => x.RegisterId == registerId).ToArray();
        Assert.Equal(2, invalidations.Length);
        Assert.Contains(invalidations, x => x.ReadingId == boundary.Id);
        Assert.Contains(invalidations, x => x.ReadingId == excess.Id);
    }
}
