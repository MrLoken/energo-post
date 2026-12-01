using Energo.Domain.Common;
namespace Energo.Domain.Modules.Metering;

public sealed record RegisterDefinition
{
    public Guid Id { get; }
    public string Zone { get; }
    public decimal? Modulus { get; }
    public string? Name { get; }
    public Guid? UnitId { get; }
    public RegisterDefinition(Guid id, string zone, decimal? modulus)
    { Id = Rules.Id(id); Zone = Rules.Text(zone, 50); Modulus = modulus is null ? null : Rules.Positive(Rules.Decimal(modulus.Value)); }
    public RegisterDefinition(Guid id, string zone, decimal? modulus, string name, Guid unitId) : this(id, zone, modulus)
    { Name = Rules.Text(name, 500); UnitId = Rules.Id(unitId); }

    public void ValidateValue(decimal value)
    {
        Rules.NonNegative(Rules.Decimal(value));
        Rules.Require(Modulus is null || value < Modulus, "outsideRegisterRange", "Value must be below register modulus.");
    }
}
public enum VerificationResult { Passed, Failed }

public sealed record Verification(DateOnly PerformedOn, DateOnly ValidUntil, Guid DocumentId,
    VerificationResult Result = VerificationResult.Passed);
public sealed partial class Meter : AggregateRoot
{
    public string SerialNumber { get; }
    public string? Manufacturer { get; }
    public string? Model { get; }
    public IReadOnlyList<Guid> FileIds { get; } = [];
    public DateOnly? InitialVerificationDueOn { get; }
    public DateOnly? VerificationDueOn => _verifications.OrderBy(x => x.PerformedOn).LastOrDefault() switch
    {
        { Result: VerificationResult.Passed } verification => verification.ValidUntil,
        { Result: VerificationResult.Failed } verification => verification.PerformedOn,
        _ => InitialVerificationDueOn
    };
    public Guid ResourceId { get; }
    public IReadOnlyList<RegisterDefinition> Registers { get; }
    private readonly List<Verification> _verifications = [];
    public IReadOnlyList<Verification> Verifications => _verifications.AsReadOnly();
    public Meter(Guid id, string serialNumber, Guid resourceId, IEnumerable<RegisterDefinition> registers) : base(id)
    {
        SerialNumber = Rules.Text(serialNumber); ResourceId = Rules.Id(resourceId); Registers = Rules.Snapshot(registers);
        Rules.Require(Registers.Count > 0 && Registers.Select(r => r.Id).Distinct().Count() == Registers.Count && Registers.Select(r => r.Zone).Distinct().Count() == Registers.Count,
            "invalidRegisters", "Registers and tariff zones must be nonempty and unique.");
    }
    public Meter(Guid id, string serialNumber, Guid resourceId, string manufacturer, string model,
        DateOnly? initialVerificationDueOn, IEnumerable<Guid> fileIds) : base(id)
    {
        SerialNumber = Rules.Text(serialNumber);
        ResourceId = Rules.Id(resourceId);
        Manufacturer = Rules.Text(manufacturer);
        Model = Rules.Text(model);
        InitialVerificationDueOn = initialVerificationDueOn;
        FileIds = Rules.Ids(fileIds);
        Registers = [];
    }

    public void Verify(DateOnly performedOn, DateOnly validUntil, Guid documentId, ChangeContext context) =>
        Verify(performedOn, validUntil, documentId, VerificationResult.Passed, context);

    public void Verify(DateOnly performedOn, DateOnly validUntil, Guid documentId, VerificationResult result, ChangeContext context)
    {
        EnsureChange(context); Rules.Id(documentId);
        Rules.Require(performedOn <= DateOnly.FromDateTime(context.At.UtcDateTime) && validUntil >= performedOn, "invalidVerification", "Invalid verification dates.");
        _verifications.Add(new(performedOn, validUntil, documentId, Rules.EnumValue(result)));
        Changed("meterVerified", context);
    }
    public void Retire(bool hasActiveInstallation, ChangeContext context)
    { EnsureChange(context); Rules.Require(!hasActiveInstallation, "meterInstalled", "Uninstall meter first."); Archive(context); }
}

public enum RegisterEventKind { Reset, Rollover }
public sealed record RegisterEvent
{
    public Guid RegisterId { get; }
    public DateTimeOffset At { get; }
    public RegisterEventKind Kind { get; }
    public decimal Before { get; }
    public decimal After { get; }
    public int RolloverCount { get; }
    public RegisterEvent(Guid registerId, DateTimeOffset at, RegisterEventKind kind, decimal before, decimal after, int rolloverCount)
    {
        RegisterId = Rules.Id(registerId); At = at.ToUniversalTime(); Kind = Rules.EnumValue(kind);
        Before = Rules.NonNegative(Rules.Decimal(before)); After = Rules.NonNegative(Rules.Decimal(after));
        Rules.Require(kind == RegisterEventKind.Reset ? rolloverCount == 0 : rolloverCount > 0, "invalidRolloverCount", "Reset has zero rollovers; rollover requires an explicit positive count.");
        RolloverCount = rolloverCount;
    }
}
public sealed partial class Installation : AggregateRoot
{
    public Guid MeterId { get; }
    public Guid PointId { get; }
    public EffectivePeriod Period { get; private set; }
    public Timeline<decimal> Coefficient { get; private set; }
    public IReadOnlyList<RegisterDefinition> Registers { get; } = [];
    public IReadOnlyDictionary<Guid, decimal> InitialValues { get; }
    public IReadOnlyDictionary<Guid, decimal>? FinalValues { get; private set; }
    private readonly List<RegisterEvent> _registerEvents = [];
    public IReadOnlyList<RegisterEvent> RegisterEvents => _registerEvents.AsReadOnly();
    public Installation(Guid id, Guid meterId, Guid pointId, DateTimeOffset from, decimal coefficient, IReadOnlyDictionary<Guid, decimal> initialValues) : base(id)
    {
        MeterId = Rules.Id(meterId); PointId = Rules.Id(pointId); Period = new(from, null);
        Coefficient = new(Period, Rules.Positive(Rules.Decimal(coefficient))); InitialValues = ValidateValues(initialValues);
    }
    public Installation(Guid id, Guid meterId, Guid pointId, DateTimeOffset from, decimal coefficient,
        IReadOnlyDictionary<Guid, decimal> initialValues, IEnumerable<RegisterDefinition> registers)
        : this(id, meterId, pointId, from, coefficient, initialValues)
    {
        Registers = Rules.Snapshot(registers);
        Rules.Require(Registers.Count == InitialValues.Count && Registers.Select(x => x.Id).Order().SequenceEqual(InitialValues.Keys.Order()),
            "missingRegister", "Provide an initial value for every register.");
        Rules.Require(Registers.Select(x => x.Zone).Distinct(StringComparer.Ordinal).Count() == Registers.Count,
            "invalidRegisters", "Tariff zones cannot repeat.");
        foreach (var register in Registers) register.ValidateValue(InitialValues[register.Id]);
    }

    public void ChangeCoefficient(DateTimeOffset from, decimal coefficient, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(Period.Contains(from), "outsideInstallation", "Coefficient date is outside installation.");
        Coefficient = Coefficient.Replace(new(from, Period.To), Rules.Positive(Rules.Decimal(coefficient)), context.Reason); Changed("coefficientChanged", context);
    }
    public void RecordEvent(RegisterEvent entry, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(Period.Contains(entry.At) && InitialValues.ContainsKey(entry.RegisterId), "invalidRegisterEvent", "Event must belong to this installation.");
        Rules.Require(!_registerEvents.Any(e => e.At == entry.At && e.RegisterId == entry.RegisterId), "duplicateRegisterEvent", "Register event already exists.");
        if (Registers.FirstOrDefault(x => x.Id == entry.RegisterId) is { } register)
        {
            register.ValidateValue(entry.Before);
            register.ValidateValue(entry.After);
            if (entry.Kind == RegisterEventKind.Rollover)
            {
                Rules.Require(register.Modulus is not null, "missingRollover", "Rollover requires a defined modulus.");
                Rules.Require(entry.After - entry.Before + entry.RolloverCount * register.Modulus >= 0,
                    "invalidRegisterEvent", "Rollover would imply a negative change.");
            }
        }
        _registerEvents.Add(entry); Changed("registerEventRecorded", context);
    }
    public void Remove(DateTimeOffset to, IReadOnlyDictionary<Guid, decimal> finalValues, ChangeContext context, bool replacing = false)
    {
        EnsureChange(context); Rules.Require(Period.To is null && to > Period.From && to <= context.At, "invalidRemoval", "Invalid removal boundary.");
        var values = ValidateValues(finalValues);
        Rules.Require(values.Keys.Order().SequenceEqual(InitialValues.Keys.Order()), "missingRegister", "Provide final values for every installed register.");
        Rules.Require(_registerEvents.All(e => e.At < to), "eventsAfterRemoval", "Removal cannot precede recorded events.");
        foreach (var register in Registers) register.ValidateValue(values[register.Id]);
        var active = Coefficient.Entries.Where(x => x.Period.From < to)
            .Select(x => x.Period.To <= to ? x : new EffectiveValue<decimal>(new(x.Period.From, to), x.Value));
        Coefficient = Timeline<decimal>.Restore(active, Coefficient.History.Append(new(Coefficient.Entries, context.Reason)));
        Period = new(Period.From, to);
        FinalValues = values;
        Changed(replacing ? "meterReplaced" : "meterRemoved", context);
    }
    private static IReadOnlyDictionary<Guid, decimal> ValidateValues(IReadOnlyDictionary<Guid, decimal> values)
    {
        Rules.Require(values.Count > 0, "missingRegister", "At least one register is required.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(values.ToDictionary(x => Rules.Id(x.Key), x => Rules.NonNegative(Rules.Decimal(x.Value))));
    }
    public static void EnsureNoOverlap(IEnumerable<Installation> installations)
    {
        var list = installations.ToArray();
        for (var i = 0; i < list.Length; i++) for (var j = i + 1; j < list.Length; j++)
            Rules.Require(!(list[i].MeterId == list[j].MeterId || list[i].PointId == list[j].PointId) || !list[i].Period.Overlaps(list[j].Period),
                "overlappingInstallations", "A meter and point can have only one installation at a time.");
    }
}
