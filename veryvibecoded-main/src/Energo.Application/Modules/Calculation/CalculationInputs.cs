using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Calculation;

public sealed record CalculationInputs(string InputVersion, IReadOnlyList<Branch> Branches, IReadOnlyList<Space> Spaces,
    IReadOnlyList<MeteringPoint> Points, IReadOnlyList<Installation> Installations, IReadOnlyList<Reading> Readings,
    IReadOnlyList<PeriodObservation> Volumes, IReadOnlyList<TariffAssignmentRevision> TariffAssignments,
    IReadOnlyList<Tariff> Tariffs, IReadOnlyList<AllocationRule> Allocations, IReadOnlyList<ResourceDefinition> Resources,
    IReadOnlyList<UnitDefinition> Units)
{
    public IReadOnlyList<Attendance> Attendance { get; init; } = [];
}

public interface ICalculationInputStore
{
    Task<CalculationInputs> ReadAsync(Guid[] branchIds, BranchSecurity permissions, Period period, DateTimeOffset at,
        CancellationToken cancellationToken, Guid? pointId = null, string[]? zones = null);
}
