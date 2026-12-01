using Energo.Application.Abstractions;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class CalculationInputTests(PostgreSqlFixture fixture)
{
    [PostgreSqlFact]
    public async Task Scoped_snapshot_loads_current_observations_and_the_nearest_register_boundaries()
    {
        var at = DateTimeOffset.UtcNow;
        at = at.AddTicks(-(at.Ticks % 10));
        var from = at.AddDays(-10);
        var period = new Period(from, from.AddDays(1));
        var actor = Guid.NewGuid();
        var firstBranch = Guid.NewGuid();
        var secondBranch = Guid.NewGuid();
        var pointId = Guid.NewGuid();
        var sharedPointId = Guid.NewGuid();
        var registerId = Guid.NewGuid();
        var installationId = Guid.NewGuid();
        var left = Guid.NewGuid();
        var middle = Guid.NewGuid();
        var right = Guid.NewGuid();
        var regionId = Guid.NewGuid();

        await using (var setup = fixture.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            void Add<T>(T aggregate) where T : AggregateRoot => services.GetRequiredService<IAggregateRepository<T>>()
                .Add(aggregate, new(actor, at, 1, "Synthetic calculation input"));

            var catalog = new CatalogDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Objects", CatalogKind.ObjectTypes);
            var type = new CatalogItem(Guid.NewGuid(), catalog.Id, "branch", "Branch");
            Add(new Region(regionId, regionId.ToString("N"), "Test region"));
            Add(catalog);
            Add(type);
            var lifetime = new EffectivePeriod(from.AddDays(-3), null);
            foreach (var id in new[] { firstBranch, secondBranch })
                Add(new Branch(id, id.ToString("N"), "Test branch", new("123456", "Region", "City", "Street", "1"),
                    type.Id, 1, lifetime, new(regionId, 100, "Europe/Moscow", []), []));
            var unit = new UnitDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Test energy unit", Dimension.Energy, 1);
            var resource = new ResourceDefinition(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Electricity", unit.Conversion);
            Add(unit);
            Add(resource);
            Add(new MeteringPoint(pointId, resource.Id, null, PointPurpose.Independent, [firstBranch],
                lifetime, PrimarySource.CumulativeReadings, "Single point", unit.Id, new Dictionary<Guid, FieldValue>()));
            Add(new MeteringPoint(sharedPointId, resource.Id, null, PointPurpose.Independent, [firstBranch, secondBranch],
                lifetime, PrimarySource.CumulativeReadings, "Shared point", unit.Id, new Dictionary<Guid, FieldValue>()));
            var meter = new Meter(Guid.NewGuid(), Guid.NewGuid().ToString("N"), resource.Id, "Synthetic", "Model", null, []);
            Add(meter);
            var installation = new Installation(installationId, meter.Id, pointId, lifetime.From, 1,
                new Dictionary<Guid, decimal> { [registerId] = 0 }, [new(registerId, "total", null, "Register", unit.Id)]);
            Add(installation);
            void Reading(Guid id, DateTimeOffset measuredAt, decimal value, bool pending = false) =>
                Add(new Reading(id, installationId, registerId, measuredAt, installation.Period, value,
                    ObservationSource.Manual, actor, at, pending));
            Reading(Guid.NewGuid(), from.AddDays(-2), 10);
            Reading(left, from.AddDays(-1), 20);
            Reading(middle, from.AddHours(12), 40);
            Reading(right, period.To.AddHours(1), 60);
            Reading(Guid.NewGuid(), period.To.AddHours(2), 70);
            Reading(Guid.NewGuid(), period.To, 999, pending: true);
            Add(new PeriodObservation(Guid.NewGuid(), pointId, unit.Id, PeriodObservationKind.ResourceVolume, period,
                800, ObservationSource.Manual, false, true, actor, at, "total"));
            var tariff = new Tariff(Guid.NewGuid(), "Price", [new(resource.Id, unit.Id, "total", 5, VatMode.Exempt, 0)], published: true);
            Add(tariff);
            Add(new TariffAssignmentRevision(new(Guid.NewGuid(), pointId, tariff.Id, resource.Id, "total", new(from, period.To)), "Test rate"));
            await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        }

        var scoped = new BranchSecurity([AccessScope.Branches([firstBranch])], "limited");
        async Task<CalculationInputs> Read(BranchSecurity grants)
        {
            await using var scope = fixture.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ICalculationInputStore>()
                .ReadAsync([firstBranch], grants, period, at, CancellationToken.None);
        }

        var original = await Read(scoped);
        Assert.Equal(pointId, Assert.Single(original.Points).Id);
        Assert.Equal(firstBranch, Assert.Single(original.Branches).Id);
        Assert.Equal(new[] { left, middle, right }, original.Readings.OrderBy(x => x.MeasuredAt).Select(x => x.Id));
        Assert.Equal(800m, Assert.Single(original.Volumes).Active!.Value);
        Assert.Equal(Assert.Single(original.Tariffs).Id, Assert.Single(original.TariffAssignments).Assignment.TariffId);
        Assert.Equal(Assert.Single(original.Resources).BaseUnit.Id, Assert.Single(original.Units).Id);
        var projected = ConsumptionProjection.Calculate(original, [firstBranch], period, CancellationToken.None);
        Assert.InRange(projected.Lines.Sum(x => x.Volume), 25m, 26m);
        Assert.All(projected.Lines, line =>
        {
            Assert.Equal(firstBranch, line.BranchId);
            Assert.Equal(pointId, line.PointId);
            Assert.NotNull(line.Cost);
        });
        Assert.Equal(period.Ticks, Assert.Single(projected.Coverage).CoveredTicks);
        var network = await Read(new([AccessScope.Network()], "network"));
        Assert.Contains(network.Points, x => x.Id == sharedPointId);
        Assert.Contains(network.Branches, x => x.Id == secondBranch);

        await using (var change = fixture.Services.CreateAsyncScope())
        {
            var services = change.ServiceProvider;
            var reading = (await services.GetRequiredService<IAggregateRepository<Reading>>().FindAsync(middle))!;
            reading.Correct(45, ObservationSource.Manual, true, false, new(actor, at, reading.Version, "Pending correction"));
            await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        Assert.Equal(original.InputVersion, (await Read(scoped)).InputVersion);

        await using (var confirm = fixture.Services.CreateAsyncScope())
        {
            var services = confirm.ServiceProvider;
            var reading = (await services.GetRequiredService<IAggregateRepository<Reading>>().FindAsync(middle))!;
            reading.Confirm(false, true, new(Guid.NewGuid(), at, reading.Version, "Reviewed"));
            await services.GetRequiredService<IUnitOfWork>().CommitAsync();
        }
        var updated = await Read(scoped);
        Assert.NotEqual(original.InputVersion, updated.InputVersion);
        Assert.Equal(45m, updated.Readings.Single(x => x.Id == middle).Active!.Value);
    }
}
