namespace Energo.Persistence.Models;

public sealed record EffectiveData<T>(EffectivePeriodData Period, T Value);
public sealed record TimelineRevisionData<T>(List<EffectiveData<T>> Entries, string Reason);
public sealed record TimelineData<T>(List<EffectiveData<T>> Entries, List<TimelineRevisionData<T>> History);
public sealed record AccessScopeData(int Kind, Guid? RegionId, List<Guid> BranchIds);
public sealed record AnomalyEvaluationData(int Verdict, decimal? Baseline, string Reason);
public sealed record AnomalyMetricData(decimal? Value, string Unit, string? Reason, decimal Coverage, decimal EstimatedShare,
    string[] MissingReasons, string AlgorithmVersion, DateTimeOffset CalculatedAt);
public sealed record PeriodData(DateTimeOffset From, DateTimeOffset To);
public sealed record SavingEstimateData(decimal MinimumRubles, decimal MaximumRubles, decimal? InvestmentRubles, PeriodData Period, string Formula, List<string> Assumptions);
public sealed record SavingAssessmentData(Guid SnapshotId, PeriodData Baseline, PeriodData ResultPeriod, decimal EstimatedActualSaving, string ComparabilityLimitations);
public sealed record WorkflowStateData(string Id, bool Initial, bool Terminal);
public sealed record WorkflowTransitionData(string Id, string From, string To, string Permission, List<Guid> RequiredFields, bool RequiresDifferentActor, Guid? GuardScriptId);
public sealed record CalculationProvenanceData(long InputVersion, string AlgorithmVersion, DateTimeOffset CalculatedAt, decimal Coverage, decimal EstimatedFraction, List<string> IncompletenessReasons);
public sealed record ConsumptionSliceData(PeriodData Period, decimal Quantity, bool Estimated);
public sealed record MoneyBreakdownData(decimal Net, decimal Vat);
public sealed record EffectivePeriodData(DateTimeOffset From, DateTimeOffset? To);
public sealed record AllocationRecipientData(Guid Id, Guid BranchId, Guid? SpaceId, decimal Weight);
public sealed record TariffRateData(Guid ResourceId, Guid UnitId, string Zone, decimal Price, int VatMode, decimal VatRate);
public sealed record UnitData(Guid Id, string Symbol, int Dimension, decimal ToBaseFactor);
public sealed record FieldDefinitionData(Guid Id, string Name, int Kind, bool Required, bool Nullable, bool Editable, bool Computed, bool Filterable, decimal? Minimum, decimal? Maximum, int MaxLength, Guid? ReferenceTypeId, Guid? UnitId, FieldValueData? DefaultValue);
public sealed record FieldValueData(string Kind, string? Text = null, decimal? Number = null, DateOnly? Date = null, bool? Boolean = null, Guid? TypeId = null, Guid? RecordId = null);
public sealed record CustomRecordMigrationData(Guid SchemaId, Dictionary<Guid, FieldValueData> Values);
public sealed record ImportRowData(int Number, bool Valid, string? ErrorCode);
public sealed record RecognizedFieldData(string Value, decimal Confidence);
public sealed record RecurrenceData(DateOnly StartsOn, DateOnly? EndsOn, TimeOnly Time, string TimeZoneId, int Frequency, int Interval, List<int> WeekDays, List<DateOnly> Exceptions);
public sealed record ChecklistItemData(Guid Id, string Label, bool Required, bool Completed, string? Comment = null);
public sealed record WorkScheduleChangeData(DateTimeOffset PreviousStart, DateTimeOffset PreviousDue, DateTimeOffset ScheduledAt,
    DateTimeOffset DueAt, Guid ActorId, DateTimeOffset At, string Reason);
public sealed record RegisterDefinitionData(Guid Id, string Zone, decimal? Modulus, string? Name = null, Guid? UnitId = null);
public sealed record VerificationData(DateOnly PerformedOn, DateOnly ValidUntil, Guid DocumentId, int Result = 0);
public sealed record RegisterEventData(Guid RegisterId, DateTimeOffset At, int Kind, decimal Before, decimal After, int RolloverCount);
public sealed record ObservationRevisionData(int Number, decimal Value, DateTimeOffset MeasuredAt, int Source, DateTimeOffset RegisteredAt, Guid AuthorId, string Reason, int State, int? Replaces, Guid? ConfirmedBy,
    Guid? Id = null, string? SourceReference = null, List<Guid>? FileIds = null);
public sealed record PeriodObservationRevisionData(int Number, PeriodData Period, decimal Value, int Source, int State, Guid AuthorId, DateTimeOffset RegisteredAt, string Reason, int? Replaces, Guid? ConfirmedBy,
    Guid? Id = null, Guid? UnitId = null, string? Zone = null, bool? Estimated = null, List<Guid>? FileIds = null, List<VolumeExternalIdData>? ExternalIds = null);
public sealed record VolumeExternalIdData(string Source, string Value);
public sealed record AddressData(string PostalCode, string Region, string Locality, string Street, string Building, decimal? Latitude, decimal? Longitude);
public sealed record ScheduleExceptionData(DateOnly Date, bool Closed, List<OpeningIntervalData> Intervals);
public sealed record BranchParametersData(Guid RegionId, decimal Area, string TimeZoneId, List<OpeningIntervalData> OpeningHours,
    List<ScheduleExceptionData>? Exceptions = null);
public sealed record EquipmentMarkerData(Guid EquipmentId, int Page, decimal X, decimal Y);
public sealed record OpeningIntervalData(int Day, TimeOnly Opens, TimeOnly Closes, bool EndsNextDay);
