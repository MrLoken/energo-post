using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
namespace Energo.Domain.Modules.Registry;

public sealed record Address
{
    public string PostalCode { get; }
    public string Region { get; }
    public string Locality { get; }
    public string Street { get; }
    public string Building { get; }
    public decimal? Latitude { get; }
    public decimal? Longitude { get; }
    public Address(string postalCode, string region, string locality, string street, string building, decimal? latitude = null, decimal? longitude = null)
    {
        PostalCode = Rules.Text(postalCode, 20); Region = Rules.Text(region); Locality = Rules.Text(locality);
        Street = Rules.Text(street); Building = Rules.Text(building);
        Rules.Require(latitude is null or >= -90 and <= 90 && longitude is null or >= -180 and <= 180, "invalidCoordinates", "Invalid geographic coordinates.");
        Rules.Require(latitude.HasValue == longitude.HasValue, "invalidCoordinates", "Provide both coordinates or neither.");
        Latitude = latitude; Longitude = longitude;
    }
}

public sealed record OpeningInterval
{
    public DayOfWeek Day { get; }
    public TimeOnly Opens { get; }
    public TimeOnly Closes { get; }
    public bool EndsNextDay { get; }
    public OpeningInterval(DayOfWeek day, TimeOnly opens, TimeOnly closes, bool endsNextDay)
    {
        Rules.EnumValue(day); Rules.Require(endsNextDay || closes > opens, "invalidOpeningHours", "Interval must have positive duration.");
        Day = day; Opens = opens; Closes = closes; EndsNextDay = endsNextDay;
    }
}

public sealed record ScheduleException(DateOnly Date, bool Closed, IReadOnlyList<OpeningInterval> Intervals);

public sealed record BranchParameters
{
    public Guid RegionId { get; }
    public decimal Area { get; }
    public string TimeZoneId { get; }
    public IReadOnlyList<OpeningInterval> OpeningHours { get; }
    public IReadOnlyList<ScheduleException> Exceptions { get; }
    public BranchParameters(Guid regionId, decimal area, string timeZoneId, IEnumerable<OpeningInterval> openingHours, IEnumerable<ScheduleException>? exceptions = null)
    {
        RegionId = Rules.Id(regionId); Area = Rules.Positive(Rules.Decimal(area));
        _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); TimeZoneId = timeZoneId;
        OpeningHours = Rules.Snapshot(openingHours);
        Exceptions = Rules.Snapshot((exceptions ?? []).Select(x => x with { Intervals = Rules.Snapshot(x.Intervals) }));
        Rules.Require(OpeningHours.Count <= 28 && Exceptions.Count <= 366 &&
            Exceptions.Select(x => x.Date).Distinct().Count() == Exceptions.Count, "invalidOpeningHours", "Invalid schedule or duplicate exception date.");
        ValidateIntervals(OpeningHours, true);
        foreach (var exception in Exceptions)
        {
            Rules.Require(exception.Intervals.Count <= 10 && (!exception.Closed || exception.Intervals.Count == 0)
                && exception.Intervals.All(x => x.Day == exception.Date.DayOfWeek),
                "invalidOpeningHours", "Invalid date-specific schedule.");
            ValidateIntervals(exception.Intervals, false);
        }
    }

    private static void ValidateIntervals(IReadOnlyList<OpeningInterval> intervals, bool weekly)
    {
        var slots = intervals.Select(h => ((int)h.Day * 1440 + h.Opens.Hour * 60 + h.Opens.Minute,
            (int)h.Day * 1440 + h.Closes.Hour * 60 + h.Closes.Minute + (h.EndsNextDay ? 1440 : 0))).ToArray();
        for (var i = 0; i < slots.Length; i++) for (var k = i + 1; k < slots.Length; k++)
            foreach (var shift in weekly ? new[] { -10080, 0, 10080 } : [0])
                Rules.Require(!(slots[i].Item1 < slots[k].Item2 + shift && slots[k].Item1 + shift < slots[i].Item2), "overlappingHours", "Opening intervals overlap.");
    }
}

public sealed partial class Branch : AggregateRoot
{
    public string Code { get; }
    public string Name { get; private set; }
    public Address Address { get; private set; }
    public Guid TypeId { get; private set; }
    public int Floors { get; private set; }
    public DateOnly? OperationFrom { get; private set; }
    public DateOnly? OperationTo { get; private set; }
    public Guid? SchemaId { get; private set; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; private set; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(new Dictionary<Guid, FieldValue>());
    public IReadOnlyList<Guid> ResponsibleUserIds { get; private set; }
    public IReadOnlyList<Guid> PhotoFileIds { get; private set; } = [];
    public IReadOnlyList<Guid> DocumentFileIds { get; private set; } = [];
    public Timeline<BranchParameters> Parameters { get; private set; }
    public Branch(Guid id, string code, string name, Address address, Guid typeId, int floors, EffectivePeriod operation,
        BranchParameters parameters, IEnumerable<Guid> responsibleUsers,
        DateOnly? operationFrom = null, DateOnly? operationTo = null, Guid? schemaId = null,
        IReadOnlyDictionary<Guid, FieldValue>? fields = null, IEnumerable<Guid>? photos = null, IEnumerable<Guid>? documents = null) : base(id)
    {
        Code = Rules.Text(code, 50); Name = Rules.Text(name); Address = address; TypeId = Rules.Id(typeId);
        Rules.Require(floors is >= 1 and <= 300, "invalidFloors", "Floors must be in 1..300."); Floors = floors;
        ResponsibleUserIds = Rules.Ids(responsibleUsers); Parameters = new(operation, parameters);
        PhotoFileIds = Rules.Ids(photos ?? []);
        DocumentFileIds = Rules.Ids(documents ?? []);
        OperationFrom = operationFrom;
        OperationTo = operationTo;
        SchemaId = schemaId;
        if (fields is not null) SetFields(fields);
    }
    public void Update(string name, Address address, Guid typeId, IEnumerable<Guid> responsibleUsers, IEnumerable<Guid> photos, IEnumerable<Guid> documents, ChangeContext context, int? floors = null, IReadOnlyDictionary<Guid, FieldValue>? fields = null)
    {
        EnsureChange(context); var n = Rules.Text(name); var type = Rules.Id(typeId); var users = Rules.Ids(responsibleUsers);
        var photoIds = Rules.Ids(photos); var fileIds = Rules.Ids(documents);
        var floorCount = floors ?? Floors;
        Rules.Require(floorCount is >= 1 and <= 300, "invalidFloors", "Floors must be in 1..300.");
        Name = n; Address = address; TypeId = type; ResponsibleUserIds = users; PhotoFileIds = photoIds; DocumentFileIds = fileIds;
        Floors = floorCount;
        if (fields is not null) SetFields(fields);
        Changed("branchUpdated", context);
    }
    public void AdoptExtensionSchema(EntitySchema schema, ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(schema.State == DefinitionState.Published, "unpublishedSchema", "Only a published extension is available.");
        schema.Validate(Fields, false);
        SchemaId = schema.Id;
        Changed("branchExtensionUpdated", context);
    }
    private void SetFields(IReadOnlyDictionary<Guid, FieldValue> fields) =>
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(fields.ToDictionary());

    public void ChangeParameters(EffectivePeriod period, BranchParameters parameters, ChangeContext context)
    { EnsureChange(context); Parameters = Parameters.Replace(period, parameters, context.Reason); Changed("branchHistoryCorrected", context); }
    public void Close(ChangeContext context, bool hasUnfinishedWork)
    { EnsureChange(context); Rules.Require(!hasUnfinishedWork, "unfinishedWork", "Resolve unfinished work first."); Archive(context); }
}

public sealed partial class Space : AggregateRoot
{
    public Guid BranchId { get; }
    public string Name { get; private set; }
    public int Floor { get; private set; }
    public Guid? SchemaId { get; private set; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; private set; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(new Dictionary<Guid, FieldValue>());
    public Timeline<decimal> Area { get; private set; }
    public Space(Guid id, Guid branchId, string name, int floor, EffectivePeriod period, decimal area, Guid? schemaId = null,
        IReadOnlyDictionary<Guid, FieldValue>? fields = null) : base(id)
    {
        BranchId = Rules.Id(branchId); Name = Rules.Text(name); Rules.Require(floor is >= -10 and <= 300, "invalidFloor", "Invalid floor."); Floor = floor;
        Area = new(period, Rules.Positive(Rules.Decimal(area)));
        SchemaId = schemaId;
        if (fields is not null) SetFields(fields);
    }
    public void Update(string name, int floor, decimal area, EffectivePeriod currentPeriod,
        IReadOnlyDictionary<Guid, FieldValue> fields, ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(floor is >= -10 and <= 300, "invalidFloor", "Invalid floor.");
        var validatedName = Rules.Text(name);
        var validatedArea = Rules.Positive(Rules.Decimal(area));
        if (Area.At(currentPeriod.From) != validatedArea)
            Area = Area.Replace(currentPeriod, validatedArea, context.Reason);
        Name = validatedName;
        Floor = floor;
        SetFields(fields);
        Changed("spaceUpdated", context);
    }

    public void Retire(ChangeContext context, bool inUse)
    {
        EnsureChange(context);
        Rules.Require(!inUse, "spaceInUse", "An active object still uses this space.");
        Archive(context);
    }

    private void SetFields(IReadOnlyDictionary<Guid, FieldValue> fields) =>
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(fields.ToDictionary());

    public void ChangeArea(EffectivePeriod period, decimal area, ChangeContext context)
    { EnsureChange(context); Area = Area.Replace(period, Rules.Positive(Rules.Decimal(area)), context.Reason); Changed("spaceAreaChanged", context); }
}

public sealed partial class Equipment : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid? SpaceId { get; private set; }
    public Guid TypeId { get; private set; }
    public string Name { get; private set; }
    public string? SerialNumber { get; private set; }
    public DateOnly? InstalledOn { get; private set; }
    public Guid? SchemaId { get; private set; }
    public IReadOnlyList<Guid> FileIds { get; private set; } = [];
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; private set; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(new Dictionary<Guid, FieldValue>());
    public Equipment(Guid id, Guid branchId, Guid? spaceId, Guid typeId, string name, string? serialNumber, DateOnly? installedOn,
        Guid? schemaId = null, IReadOnlyDictionary<Guid, FieldValue>? fields = null, IEnumerable<Guid>? fileIds = null) : base(id)
    {
        BranchId = Rules.Id(branchId); SpaceId = spaceId is null ? null : Rules.Id(spaceId.Value); TypeId = Rules.Id(typeId);
        Name = Rules.Text(name); SerialNumber = serialNumber is null ? null : Rules.Text(serialNumber); InstalledOn = installedOn;
        SchemaId = schemaId;
        if (fields is not null) SetFields(fields);
        FileIds = Rules.Ids(fileIds ?? []);
    }
    public void Update(Guid? spaceId, Guid typeId, string name, string? serialNumber, DateOnly? installedOn,
        IReadOnlyDictionary<Guid, FieldValue> fields, IEnumerable<Guid> fileIds, ChangeContext context)
    {
        EnsureChange(context);
        var verifiedSpace = spaceId is { } space ? Rules.Id(space) : (Guid?)null;
        var verifiedType = Rules.Id(typeId);
        var verifiedName = Rules.Text(name);
        var verifiedSerial = serialNumber is null ? null : Rules.Text(serialNumber);
        var files = Rules.Ids(fileIds);
        SpaceId = verifiedSpace;
        TypeId = verifiedType;
        Name = verifiedName;
        SerialNumber = verifiedSerial;
        InstalledOn = installedOn;
        SetFields(fields);
        FileIds = files;
        Changed("equipmentUpdated", context);
    }

    private void SetFields(IReadOnlyDictionary<Guid, FieldValue> fields) =>
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(fields.ToDictionary());

    public void Retire(ChangeContext context, bool hasUnfinishedWork)
    { EnsureChange(context); Rules.Require(!hasUnfinishedWork, "unfinishedWork", "Resolve equipment work first."); Archive(context); }
}
