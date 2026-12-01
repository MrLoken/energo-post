using Energo.Application.Modules.Calculation;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Xunit;

namespace Energo.Api.Tests;

public sealed class ConsumptionProjectionTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Region = Guid.NewGuid();
    private static readonly Unit Unit = new(Guid.NewGuid(), "kWh", Dimension.Energy, 1);
    private static readonly ResourceDefinition Resource = new(Guid.NewGuid(), "electricity", "Electricity", Unit);

    [Fact]
    public void Local_day_boundaries_split_by_elapsed_UTC_duration_across_DST()
    {
        var from = new DateTimeOffset(2025, 3, 9, 5, 0, 0, TimeSpan.Zero);
        var period = new Period(from, from.AddHours(47));
        var branch = BranchAt(from, "America/New_York", 100);
        var point = PointAt(from, [branch.Id]);
        var volume = VolumeFor(point, period, 47);

        var result = ConsumptionProjection.Calculate(Inputs([branch], [point], [volume]), [branch.Id], period, CancellationToken.None);

        Assert.Equal(new decimal[] { 23, 24 }, result.Lines.Select(x => x.Volume));
        Assert.Equal(from.AddHours(23), result.Lines[0].Period.To);
        Assert.All(result.Lines, line => Assert.Null(line.Cost));
        var coverage = Assert.Single(result.Coverage);
        Assert.Equal(period.Ticks, coverage.CoveredTicks);
        Assert.Equal(0, coverage.TariffTicks);
        Assert.Equal(new[] { "missingTariff" }, coverage.Reasons);
    }

    [Fact]
    public void Historical_area_changes_split_the_allocation_and_preserve_total_volume_and_cost()
    {
        var from = new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var period = new Period(from, from.AddDays(2));
        var first = BranchAt(from, "UTC", 100);
        var second = BranchAt(from, "UTC", 200);
        second.ChangeParameters(new(from.AddDays(1), null), new(Region, 100, "UTC", []),
            new(Actor, period.To, second.Version, "Reduced area"));
        var point = PointAt(from, [first.Id, second.Id]);
        var volume = VolumeFor(point, period, 600);
        var allocation = new AllocationRule(Guid.NewGuid(), point.Id, new(from, null), AllocationMethod.HistoricalArea,
            [new(first.Id, first.Id, null, 0), new(second.Id, second.Id, null, 0)]);
        allocation.Publish(new(Actor, from, allocation.Version, "Historical areas"), new Dictionary<Guid, decimal>
        {
            [first.Id] = 100, [second.Id] = 200
        });
        var rate = new Tariff(Guid.NewGuid(), "Energy", [new(Resource.Id, Unit.Id, "total", .1m, VatMode.Exempt, 0)], published: true);
        var assignment = new TariffAssignmentRevision(new(Guid.NewGuid(), point.Id, rate.Id, Resource.Id, "total", new(from, null)), "Price");
        var inputs = Inputs([first, second], [point], [volume]) with
        {
            TariffAssignments = [assignment], Tariffs = [rate], Allocations = [allocation]
        };

        var result = ConsumptionProjection.Calculate(inputs, [first.Id, second.Id], period, CancellationToken.None);

        Assert.Equal(new decimal[] { 100, 150 }, result.Lines.Where(x => x.BranchId == first.Id).Select(x => x.Volume));
        Assert.Equal(new decimal[] { 200, 150 }, result.Lines.Where(x => x.BranchId == second.Id).Select(x => x.Volume));
        Assert.Equal(600m, result.Lines.Sum(x => x.Volume));
        Assert.Equal(60m, result.Lines.Sum(x => x.Cost!.Gross));
        Assert.All(result.Lines, line =>
        {
            Assert.Equal(allocation.Id, line.AllocationRuleId);
            Assert.Equal(rate.Id, line.TariffId);
            Assert.Equal(volume.Id, Assert.Single(line.ObservationIds));
        });
    }

    [Fact]
    public void Shared_unallocated_quantity_and_control_points_do_not_inflate_branch_totals()
    {
        var from = new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var period = new Period(from, from.AddDays(1));
        var first = BranchAt(from, "UTC", 100);
        var second = BranchAt(from, "UTC", 120);
        var point = PointAt(from, [first.Id, second.Id]);
        var control = new MeteringPoint(Guid.NewGuid(), Resource.Id, point.Id, PointPurpose.ControlSubmeter, [first.Id],
            new(from, null), PrimarySource.PeriodVolumes);
        var inputs = Inputs([first, second], [point, control], [VolumeFor(point, period, 100), VolumeFor(control, period, 50)]);

        var result = ConsumptionProjection.Calculate(inputs, [first.Id], period, CancellationToken.None);

        var detail = Assert.Single(result.Lines);
        Assert.Equal(control.Id, detail.PointId);
        Assert.False(detail.IncludedInTotals);
        var summary = Assert.Single(result.Coverage);
        Assert.Equal(point.Id, summary.PointId);
        Assert.Contains("unallocated", summary.Reasons);
    }

    private static Branch BranchAt(DateTimeOffset from, string zone, decimal area) =>
        new(Guid.NewGuid(), "branch", "Test branch", new("123456", "Region", "City", "Street", "1"), Guid.NewGuid(), 1,
            new(from, null), new(Region, area, zone, []), []);

    private static MeteringPoint PointAt(DateTimeOffset from, Guid[] branches) =>
        new(Guid.NewGuid(), Resource.Id, null, PointPurpose.Independent, branches, new(from, null), PrimarySource.PeriodVolumes);

    private static PeriodObservation VolumeFor(MeteringPoint point, Period period, decimal quantity) =>
        new(Guid.NewGuid(), point.Id, Unit.Id, PeriodObservationKind.ResourceVolume, period, quantity, ObservationSource.Manual,
            false, false, Actor, period.To, "total");

    private static CalculationInputs Inputs(Branch[] branches, MeteringPoint[] points, PeriodObservation[] volumes) =>
        new("version", branches, [], points, [], [], volumes, [], [], [], [Resource], []);
}
