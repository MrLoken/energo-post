using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Energo.Persistence.Models;
namespace Energo.Infrastructure.Mapping;

public static partial class StorageMapper
{
    internal static AccessScopeData ToData(AccessScope value) => new((int)value.Kind, value.RegionId, value.BranchIds.ToList());
    internal static AccessScope FromData(AccessScopeData value) => Rules.EnumValue((ScopeKind)value.Kind) switch
    { ScopeKind.Network => AccessScope.Network(), ScopeKind.Region => AccessScope.Region(value.RegionId ?? throw new InvalidDataException("Missing region")), ScopeKind.Branches => AccessScope.Branches(value.BranchIds), _ => throw new InvalidDataException("Invalid scope") };
    private static AnomalyEvaluationData ToData(AnomalyEvaluation value) => new((int)value.Verdict, value.Baseline is null ? null : value.Baseline.Value, value.Reason);
    private static AnomalyEvaluation FromData(AnomalyEvaluationData value) => new(Rules.EnumValue((AnomalyVerdict)value.Verdict), value.Baseline is null ? null : value.Baseline.Value, value.Reason);
    private static PeriodData ToData(Period value) => new(value.From, value.To);
    private static Period FromData(PeriodData value) => new(value.From, value.To);
    private static SavingEstimateData ToData(SavingEstimate value) => new(value.MinimumRubles, value.MaximumRubles, value.InvestmentRubles is null ? null : value.InvestmentRubles.Value, ToData(value.Period), value.Formula, value.Assumptions.Select(item => item).ToList());
    private static SavingEstimate FromData(SavingEstimateData value) => new(value.MinimumRubles, value.MaximumRubles, value.InvestmentRubles is null ? null : value.InvestmentRubles.Value, FromData(value.Period), value.Formula, value.Assumptions.Select(item => item).ToList());
    private static SavingAssessmentData ToData(SavingAssessment value) => new(value.SnapshotId, ToData(value.Baseline), ToData(value.ResultPeriod), value.EstimatedActualSaving, value.ComparabilityLimitations);
    private static SavingAssessment FromData(SavingAssessmentData value) => new(value.SnapshotId, FromData(value.Baseline), FromData(value.ResultPeriod), value.EstimatedActualSaving, value.ComparabilityLimitations);
    private static WorkflowStateData ToData(WorkflowState value) => new(value.Id, value.Initial, value.Terminal);
    private static WorkflowState FromData(WorkflowStateData value) => new(value.Id, value.Initial, value.Terminal);
    private static WorkflowTransitionData ToData(WorkflowTransition value) => new(value.Id, value.From, value.To, value.Permission, value.RequiredFields.Select(item => item).ToList(), value.RequiresDifferentActor, value.GuardScriptId is null ? null : value.GuardScriptId.Value);
    private static WorkflowTransition FromData(WorkflowTransitionData value) => new(value.Id, value.From, value.To, value.Permission, value.RequiredFields.Select(item => item).ToList(), value.RequiresDifferentActor, value.GuardScriptId is null ? null : value.GuardScriptId.Value);
    private static CalculationProvenanceData ToData(CalculationProvenance value) => new(value.InputVersion, value.AlgorithmVersion, value.CalculatedAt, value.Coverage, value.EstimatedFraction, value.IncompletenessReasons.Select(item => item).ToList());
    private static CalculationProvenance FromData(CalculationProvenanceData value) => new(value.InputVersion, value.AlgorithmVersion, value.CalculatedAt, value.Coverage, value.EstimatedFraction, value.IncompletenessReasons.Select(item => item).ToList());
    private static ConsumptionSliceData ToData(ConsumptionSlice value) => new(ToData(value.Period), value.Quantity, value.Estimated);
    private static ConsumptionSlice FromData(ConsumptionSliceData value) => new(FromData(value.Period), value.Quantity, value.Estimated);
    private static MoneyBreakdownData ToData(MoneyBreakdown value) => new(value.Net, value.Vat);
    private static MoneyBreakdown FromData(MoneyBreakdownData value) => new(value.Net, value.Vat);
    private static EffectivePeriodData ToData(EffectivePeriod value) => new(value.From, value.To is null ? null : value.To.Value);
    private static EffectivePeriod FromData(EffectivePeriodData value) => new(value.From, value.To is null ? null : value.To.Value);
    private static AllocationRecipientData ToData(AllocationRecipient value) => new(value.Id, value.BranchId, value.SpaceId is null ? null : value.SpaceId.Value, value.Weight);
    private static AllocationRecipient FromData(AllocationRecipientData value) => new(value.Id, value.BranchId, value.SpaceId is null ? null : value.SpaceId.Value, value.Weight);
    private static TariffRateData ToData(TariffRate value) => new(value.ResourceId, value.UnitId, value.Zone, value.Price, (int)value.VatMode, value.VatRate);
    private static TariffRate FromData(TariffRateData value) => new(value.ResourceId, value.UnitId, value.Zone, value.Price, Rules.EnumValue((VatMode)value.VatMode), value.VatRate);
    private static UnitData ToData(Unit value) => new(value.Id, value.Symbol, (int)value.Dimension, value.ToBaseFactor);
    private static Unit FromData(UnitData value) => new(value.Id, value.Symbol, Rules.EnumValue((Dimension)value.Dimension), value.ToBaseFactor);
    private static FieldDefinitionData ToData(FieldDefinition value) => new(value.Id, value.Name, (int)value.Kind, value.Required, value.Nullable, value.Editable, value.Computed, value.Filterable, value.Minimum is null ? null : value.Minimum.Value, value.Maximum is null ? null : value.Maximum.Value, value.MaxLength, value.ReferenceTypeId is null ? null : value.ReferenceTypeId.Value, value.UnitId is null ? null : value.UnitId.Value, value.DefaultValue is null ? null : ToData(value.DefaultValue));
    private static FieldDefinition FromData(FieldDefinitionData value) => new(value.Id, value.Name, Rules.EnumValue((FieldKind)value.Kind), value.Required, value.Nullable, value.Editable, value.Computed, value.Filterable, value.Minimum is null ? null : value.Minimum.Value, value.Maximum is null ? null : value.Maximum.Value, value.MaxLength, value.ReferenceTypeId is null ? null : value.ReferenceTypeId.Value, value.UnitId is null ? null : value.UnitId.Value, value.DefaultValue is null ? null : FromData(value.DefaultValue));
    private static FieldValueData ToData(FieldValue value) => value switch
    { TextValue v => new("text", Text: v.Value), NumberValue v => new("number", Number: v.Value), DateValue v => new("date", Date: v.Value), BooleanValue v => new("boolean", Boolean: v.Value), ReferenceValue v => new("reference", TypeId: v.TypeId, RecordId: v.RecordId), NullValue => new("null"), _ => throw new InvalidDataException("Unknown field value") };
    internal static FieldValue FromData(FieldValueData value) => value.Kind switch
    { "text" => new TextValue(value.Text ?? throw new InvalidDataException()), "number" => new NumberValue(value.Number ?? throw new InvalidDataException()), "date" => new DateValue(value.Date ?? throw new InvalidDataException()), "boolean" => new BooleanValue(value.Boolean ?? throw new InvalidDataException()), "reference" => new ReferenceValue(value.TypeId ?? throw new InvalidDataException(), value.RecordId ?? throw new InvalidDataException()), "null" => new NullValue(), _ => throw new InvalidDataException("Unknown field discriminator") };
    private static CustomRecordMigrationData ToData(CustomRecordMigration value) => new(value.SchemaId, value.Values.ToDictionary(pair => pair.Key, pair => ToData(pair.Value)));
    private static CustomRecordMigration FromData(CustomRecordMigrationData value) => new(value.SchemaId, value.Values.ToDictionary(pair => pair.Key, pair => FromData(pair.Value)));
    private static ImportRowData ToData(ImportRow value) => new(value.Number, value.Valid, value.ErrorCode is null ? null : value.ErrorCode);
    private static ImportRow FromData(ImportRowData value) => new(value.Number, value.Valid, value.ErrorCode is null ? null : value.ErrorCode);
    private static RecognizedFieldData ToData(RecognizedField value) => new(value.Value, value.Confidence);
    private static RecognizedField FromData(RecognizedFieldData value) => new(value.Value, value.Confidence);
    private static RecurrenceData ToData(Recurrence value) => new(value.StartsOn, value.EndsOn is null ? null : value.EndsOn.Value, value.Time, value.TimeZoneId, (int)value.Frequency, value.Interval, value.WeekDays.Select(item => (int)item).ToList(), value.Exceptions.Select(item => item).ToList());
    private static Recurrence FromData(RecurrenceData value) => new(value.StartsOn, value.EndsOn is null ? null : value.EndsOn.Value, value.Time, value.TimeZoneId, Rules.EnumValue((RecurrenceFrequency)value.Frequency), value.Interval, value.WeekDays.Select(item => Rules.EnumValue((DayOfWeek)item)).ToList(), value.Exceptions.Select(item => item).ToList());
    private static ChecklistItemData ToData(ChecklistItem value) => new(value.Id, value.Label, value.Required, value.Completed, value.Comment);
    private static ChecklistItem FromData(ChecklistItemData value) => new(value.Id, value.Label, value.Required, value.Completed, value.Comment);
    private static RegisterDefinitionData ToData(RegisterDefinition value)
        => new(value.Id, value.Zone, value.Modulus, value.Name, value.UnitId);
    private static RegisterDefinition FromData(RegisterDefinitionData value)
        => value.Name is { } name && value.UnitId is { } unitId
            ? new(value.Id, value.Zone, value.Modulus, name, unitId)
            : new(value.Id, value.Zone, value.Modulus);
    private static VerificationData ToData(Verification value) => new(value.PerformedOn, value.ValidUntil, value.DocumentId, (int)value.Result);
    private static Verification FromData(VerificationData value) => new(value.PerformedOn, value.ValidUntil, value.DocumentId, Rules.EnumValue((VerificationResult)value.Result));
    private static RegisterEventData ToData(RegisterEvent value) => new(value.RegisterId, value.At, (int)value.Kind, value.Before, value.After, value.RolloverCount);
    private static RegisterEvent FromData(RegisterEventData value) => new(value.RegisterId, value.At, Rules.EnumValue((RegisterEventKind)value.Kind), value.Before, value.After, value.RolloverCount);
    private static ObservationRevisionData ToData(ObservationRevision value) =>
        new(value.Number, value.Value, value.MeasuredAt, (int)value.Source, value.RegisteredAt, value.AuthorId,
            value.Reason, (int)value.State, value.Replaces, value.ConfirmedBy, value.Id, value.SourceReference, value.FileIds?.ToList());
    private static ObservationRevision FromData(ObservationRevisionData value) =>
        new(value.Number, value.Value, value.MeasuredAt, Rules.EnumValue((ObservationSource)value.Source),
            value.RegisteredAt, value.AuthorId, value.Reason, Rules.EnumValue((ObservationState)value.State),
            value.Replaces, value.ConfirmedBy, value.Id, value.SourceReference, Rules.Snapshot(value.FileIds ?? []));
    private static PeriodObservationRevisionData ToData(PeriodObservationRevision value) =>
        new(value.Number, ToData(value.Period), value.Value, (int)value.Source, (int)value.State,
            value.AuthorId, value.RegisteredAt, value.Reason, value.Replaces, value.ConfirmedBy, value.Id,
            value.UnitId, value.Zone, value.Estimated, value.FileIds?.ToList(),
            value.ExternalIds?.Select(x => new VolumeExternalIdData(x.Source, x.Value)).ToList());
    private static PeriodObservationRevision FromData(PeriodObservationRevisionData value) =>
        new(value.Number, FromData(value.Period), value.Value, Rules.EnumValue((ObservationSource)value.Source),
            Rules.EnumValue((ObservationState)value.State), value.AuthorId, value.RegisteredAt, value.Reason, value.Replaces,
            value.ConfirmedBy, value.Id, value.UnitId, value.Zone, value.Estimated, Rules.Snapshot(value.FileIds ?? []),
            Rules.Snapshot((value.ExternalIds ?? []).Select(x => new VolumeExternalId(x.Source, x.Value))));
    private static AddressData ToData(Address value) => new(value.PostalCode, value.Region, value.Locality, value.Street, value.Building, value.Latitude is null ? null : value.Latitude.Value, value.Longitude is null ? null : value.Longitude.Value);
    private static Address FromData(AddressData value) => new(value.PostalCode, value.Region, value.Locality, value.Street, value.Building, value.Latitude is null ? null : value.Latitude.Value, value.Longitude is null ? null : value.Longitude.Value);
    internal static BranchParametersData ToData(BranchParameters value) => new(value.RegionId, value.Area, value.TimeZoneId, value.OpeningHours.Select(item => ToData(item)).ToList(),
        value.Exceptions.Select(x => new ScheduleExceptionData(x.Date, x.Closed, x.Intervals.Select(ToData).ToList())).ToList());
    internal static BranchParameters FromData(BranchParametersData value) => new(value.RegionId, value.Area, value.TimeZoneId, value.OpeningHours.Select(item => FromData(item)).ToList(),
        (value.Exceptions ?? []).Select(x => new ScheduleException(x.Date, x.Closed, x.Intervals.Select(FromData).ToArray())));
    private static EquipmentMarkerData ToData(EquipmentMarker value) => new(value.EquipmentId, value.Page, value.X, value.Y);
    private static EquipmentMarker FromData(EquipmentMarkerData value) => new(value.EquipmentId, value.Page, value.X, value.Y);
    private static OpeningIntervalData ToData(OpeningInterval value) => new((int)value.Day, value.Opens, value.Closes, value.EndsNextDay);
    private static OpeningInterval FromData(OpeningIntervalData value) => new(Rules.EnumValue((DayOfWeek)value.Day), value.Opens, value.Closes, value.EndsNextDay);
    private static TimelineData<TData> ToTimeline<T, TData>(Timeline<T> timeline, Func<T, TData> convert) where T : notnull => new(
        timeline.Entries.Select(e => new EffectiveData<TData>(ToData(e.Period), convert(e.Value))).ToList(),
        timeline.History.Select(h => new TimelineRevisionData<TData>(h.Entries.Select(e => new EffectiveData<TData>(ToData(e.Period), convert(e.Value))).ToList(), h.Reason)).ToList());
    private static Timeline<T> FromTimeline<TData, T>(TimelineData<TData> timeline, Func<TData, T> convert) where T : notnull => Timeline<T>.Restore(
        timeline.Entries.Select(e => new EffectiveValue<T>(FromData(e.Period), convert(e.Value))),
        timeline.History.Select(h => new TimelineRevision<T>(h.Entries.Select(e => new EffectiveValue<T>(FromData(e.Period), convert(e.Value))).ToList(), h.Reason)));
}
