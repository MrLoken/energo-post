using Energo.Domain.Common;
namespace Energo.Domain.Modules.Maintenance;

public enum RecurrenceFrequency { Days, Weeks, Months }
public sealed record Occurrence(string Key, DateOnly LocalDate, DateTimeOffset DueAt);
public sealed class Recurrence
{
    public DateOnly StartsOn { get; }
    public DateOnly? EndsOn { get; }
    public TimeOnly Time { get; }
    public string TimeZoneId { get; }
    public RecurrenceFrequency Frequency { get; }
    public int Interval { get; }
    public IReadOnlyList<DayOfWeek> WeekDays { get; }
    public IReadOnlyList<DateOnly> Exceptions { get; }
    public Recurrence(DateOnly startsOn, DateOnly? endsOn, TimeOnly time, string timeZoneId, RecurrenceFrequency frequency, int interval,
        IEnumerable<DayOfWeek>? weekDays = null, IEnumerable<DateOnly>? exceptions = null)
    {
        Rules.Require(endsOn is null || endsOn >= startsOn, "invalidRecurrence", "End cannot precede start.");
        Rules.Require(interval is >= 1 and <= 365, "invalidRecurrence", "Interval must be 1..365.");
        _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); StartsOn = startsOn; EndsOn = endsOn; Time = time; TimeZoneId = timeZoneId; Frequency = Rules.EnumValue(frequency); Interval = interval;
        WeekDays = Rules.Snapshot((weekDays ?? []).Select(Rules.EnumValue).Distinct()); Exceptions = Rules.Snapshot((exceptions ?? []).Distinct());
        Rules.Require(frequency != RecurrenceFrequency.Weeks || WeekDays.Count > 0, "missingWeekDays", "Weekly recurrence requires weekdays.");
    }
    public IReadOnlyList<Occurrence> Generate(Guid planId, DateOnly from, DateOnly through)
    {
        Rules.Id(planId); Rules.Require(through >= from && through.DayNumber - from.DayNumber < 366, "generationRange", "Generate up to 366 inclusive days.");
        List<Occurrence> result = []; var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        for (var dayNumber = from.DayNumber; dayNumber <= through.DayNumber; dayNumber++)
        {
            var date = DateOnly.FromDayNumber(dayNumber);
            if (date < StartsOn || EndsOn is { } end && date > end || Exceptions.Contains(date) || !Matches(date)) continue;
            var local = date.ToDateTime(Time, DateTimeKind.Unspecified);
            // DST gaps: first valid local minute; repeated times: earlier UTC instant (larger offset).
            if (zone.IsInvalidTime(local))
            {
                local = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified);
                while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
            }
            var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
            result.Add(new($"{planId:D}:{date:yyyy-MM-dd}", date, new DateTimeOffset(local, offset).ToUniversalTime()));
        }
        return result.AsReadOnly();
    }
    private bool Matches(DateOnly date)
    {
        var days = date.DayNumber - StartsOn.DayNumber;
        return Frequency switch
        {
            RecurrenceFrequency.Days => days % Interval == 0,
            RecurrenceFrequency.Weeks => ((date.DayNumber - (StartsOn.DayNumber - ((int)StartsOn.DayOfWeek + 6) % 7)) / 7) % Interval == 0 && WeekDays.Contains(date.DayOfWeek),
            RecurrenceFrequency.Months => ((date.Year - StartsOn.Year) * 12 + date.Month - StartsOn.Month) % Interval == 0 && date.Day == Math.Min(StartsOn.Day, DateTime.DaysInMonth(date.Year, date.Month)),
            _ => false
        };
    }
}
public sealed partial class MaintenancePlan : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid? EquipmentId { get; }
    public Timeline<Recurrence> Schedule { get; private set; }
    public MaintenancePlan(Guid id, Guid branchId, Recurrence recurrence, DateTimeOffset effectiveFrom, Guid? equipmentId = null) : base(id)
    { BranchId = Rules.Id(branchId); EquipmentId = equipmentId is { } equipment ? Rules.Id(equipment) : null; Schedule = new(new(effectiveFrom, null), recurrence); }
    public void ChangeFrom(DateTimeOffset from, Recurrence recurrence, ChangeContext context)
    { EnsureChange(context); Rules.Require(from >= context.At, "pastPlanChange", "Plan changes apply to future occurrences."); Schedule = Schedule.Replace(new(from, null), recurrence, context.Reason); Changed("maintenancePlanChanged", context); }
    public void Retire(ChangeContext context) => Archive(context);
}
