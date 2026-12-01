using System.Globalization;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Calculation;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Energo.Infrastructure.Demo;

// Explicitly opt-in local demonstration data. Never clears or replaces existing records.
public sealed class DemoDataSeeder(EnergoDbContext db, IServiceProvider services, UserManager<AppUser> users,
    IUnitOfWork unitOfWork, ICalculationRunStore calculations, IClock clock)
{
    public static Guid ServiceSubjectId => Id(20, 1);
    private static Guid Id(int group, int value) => Guid.Parse($"ece00000-0000-4000-8000-{group:x4}{value:x8}");
    private static DateTimeOffset Boundary(string date) => DateTimeOffset.Parse(date + "T00:00:00+03:00", CultureInfo.InvariantCulture).ToUniversalTime();
    private static string Text(JsonElement item, string key) => item.GetProperty(key).GetString()!;
    private static int Int(JsonElement item, string key) => item.GetProperty(key).GetInt32();

    public async Task SeedAsync(string path, string administratorEmail, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AccessCommandTransaction.LockAdministrationAsync(db, ct);
        if (await db.Set<BranchRow>().AnyAsync(x => x.Id == Id(5, 1), ct)) return;
        if (await db.Set<BranchRow>().AnyAsync(ct))
            throw new InvalidOperationException("Demo seeding requires a database without business branches.");
        var administrator = await users.FindByEmailAsync(administratorEmail)
            ?? throw new InvalidOperationException("Bootstrap the preview administrator before seeding demo data.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
        var root = document.RootElement;
        var catalog = root.GetProperty("catalog").EnumerateArray().ToArray();
        var branches = root.GetProperty("branches").EnumerateArray().OrderBy(x => Int(x, "id")).ToArray();
        var resources = catalog.Where(x => Text(x, "kind") == "resource").ToArray();
        var now = clock.UtcNow;
        var actor = administrator.Id;
        void Add<T>(T aggregate) where T : AggregateRoot => services.GetRequiredService<IAggregateRepository<T>>()
            .Add(aggregate, new(actor, now, 1, "Explicit local demonstration data"));

        foreach (var (kind, code, name, number) in new[]
        {
            (CatalogKind.ObjectTypes, "object-types", "Типы отделений", 1),
            (CatalogKind.WorkTypes, "work-types", "Виды работ", 2),
            (CatalogKind.EquipmentTypes, "equipment-types", "Типы оборудования", 3)
        })
        {
            var definition = new CatalogDefinition(Id(1, number), code, name, kind);
            Add(definition);
            var legacyKind = number == 1 ? "type" : number == 2 ? "work" : "equipment";
            foreach (var item in catalog.Where(x => Text(x, "kind") == legacyKind))
                Add(new CatalogItem(Id(4, Int(item, "id")), definition.Id, "demo-" + Int(item, "id"), Text(item, "name")));
        }
        var regionNames = branches.Select(x => Text(x, "region")).Distinct().ToArray();
        foreach (var (name, index) in regionNames.Select((name, index) => (name, index)))
            Add(new Region(Id(6, index + 1), "demo-region-" + (index + 1), name));
        foreach (var resource in resources)
        {
            var legacyId = Int(resource, "id");
            var unitId = Id(2, legacyId);
            var dimension = Text(resource, "name") is "Вода" or "Газ" ? Dimension.Volume : Dimension.Energy;
            var unit = new UnitDefinition(unitId, Text(resource, "unit"), Text(resource, "unit"), dimension, 1);
            // Water and gas share m³: the unit definition is created only once.
            if (resources.TakeWhile(x => Int(x, "id") != legacyId).Any(x => Text(x, "unit") == Text(resource, "unit")))
                unit = new UnitDefinition(Id(2, Int(resources.First(x => Text(x, "unit") == Text(resource, "unit")), "id")), Text(resource, "unit"), Text(resource, "unit"), dimension, 1);
            else Add(unit);
            var resourceId = Id(3, legacyId);
            Add(new ResourceDefinition(resourceId, "demo-resource-" + legacyId, Text(resource, "name"), unit.Conversion));
            Add(new Tariff(Id(13, legacyId), "Демонстрационный тариф · " + Text(resource, "name"),
                [new(resourceId, unit.Id, "total", resource.GetProperty("rate").GetDecimal(), VatMode.Exempt, 0)], published: true));
        }
        var service = new AppUser { Id = ServiceSubjectId, UserName = "demo-calculation-worker", Email = "worker@demo.invalid", DisplayName = "Служба расчётов", IsService = true };
        var serviceResult = await users.CreateAsync(service);
        if (!serviceResult.Succeeded) throw new InvalidOperationException("Could not create the demo calculation service subject.");
        Add(new RoleAssignment(Id(21, 1), service.Id, Role.Operations, AccessScope.Network()));
        var reviewer = new AppUser { Id = Id(20, 2), UserName = "demo-reviewer", Email = "reviewer@demo.invalid", DisplayName = "Инспектор демонстрационной сети" };
        if (!(await users.CreateAsync(reviewer)).Succeeded) throw new InvalidOperationException("Could not create the demo reviewer.");
        Add(new RoleAssignment(Id(21, 2), reviewer.Id, Role.Manager, AccessScope.Network()));
        var from = Boundary("2026-01-01");
        foreach (var branch in branches)
        {
            var legacyBranch = Int(branch, "id");
            var branchId = Id(5, legacyBranch);
            var regionId = Id(6, Array.IndexOf(regionNames, Text(branch, "region")) + 1);
            var address = Text(branch, "address");
            var split = address.LastIndexOf(',');
            var street = split >= 0 ? address[..split] : address;
            var building = split >= 0 ? address[(split + 1)..].Trim() : "1";
            var parameters = new BranchParameters(regionId, branch.GetProperty("area").GetDecimal(), "Europe/Moscow",
                Enumerable.Range(1, 6).Select(day => new OpeningInterval((DayOfWeek)day, new(9, 0), new(20, 0), false)));
            Add(new Branch(branchId, Text(branch, "code"), "ОПС " + Text(branch, "code") + " · " + Text(branch, "city"),
                new(Text(branch, "code"), Text(branch, "region"), Text(branch, "city"), street, building), Id(4, Int(branch, "type_id")),
                Int(branch, "floors"), new(from, null), parameters, [actor]));
            services.GetRequiredService<Energo.Application.Modules.Registry.IBranchHistoryStore>()
                .StageInitial(branchId, new(from, null), parameters, now);
            for (var month = 3; month <= 10; month++)
                Add(new Attendance(Id(15, legacyBranch * 100 + month), branchId,
                    new(Boundary($"2026-{month:00}-01"), Boundary($"2026-{month + 1:00}-01")),
                    Int(branch, "visitors"), "manual", false, actor, now, []));
            foreach (var resource in resources)
            {
                var legacyResource = Int(resource, "id");
                var key = legacyBranch * 100 + legacyResource;
                var unitLegacy = Int(resources.First(x => Text(x, "unit") == Text(resource, "unit")), "id");
                var unitId = Id(2, unitLegacy);
                var resourceId = Id(3, legacyResource);
                var pointId = Id(8, key);
                var point = new MeteringPoint(pointId, resourceId, null, PointPurpose.Independent, [branchId], new(from, null),
                    PrimarySource.CumulativeReadings, Text(resource, "name") + " · " + Text(branch, "code"), unitId, new Dictionary<Guid, FieldValue>());
                Add(point);
                services.GetRequiredService<Energo.Application.Modules.Metering.ISourceRuleStore>()
                    .StageInitial(pointId, new(from, null), PrimarySource.CumulativeReadings, now);
                var meter = new Meter(Id(7, key), "DEMO-" + key, resourceId, "Демо", "Учёт", null, []);
                Add(meter);
                var observations = root.GetProperty("readings").EnumerateArray()
                    .Where(x => Int(x, "branch_id") == legacyBranch && Int(x, "resource_id") == legacyResource)
                    .OrderBy(x => Text(x, "day")).ToArray();
                var installedAt = Boundary(Text(observations[0], "day")).AddDays(1);
                var register = Id(10, key);
                var installation = new Installation(Id(9, key), meter.Id, pointId, installedAt, 1,
                    new Dictionary<Guid, decimal> { [register] = observations[0].GetProperty("value").GetDecimal() },
                    [new(register, "total", null, "Основной регистр", unitId)]);
                Add(installation);
                foreach (var reading in observations)
                    Add(new Reading(Id(11, Int(reading, "id")), installation.Id, register,
                        Boundary(Text(reading, "day")).AddDays(1), installation.Period, reading.GetProperty("value").GetDecimal(),
                        ObservationSource.Manual, actor, now, false));
                Add(new TariffAssignmentRevision(new(Id(14, key), pointId, Id(13, legacyResource), resourceId, "total", new(from, null)), "Демонстрационный тариф"));
            }
        }
        foreach (var task in root.GetProperty("tasks").EnumerateArray())
        {
            var title = Text(catalog.Single(c => Int(c, "id") == Int(task, "work_id")), "name");
            var work = new WorkOrder(Id(12, Int(task, "id")), Id(5, Int(task, "branch_id")), Id(4, Int(task, "work_id")), title,
                actor, Boundary(Text(task, "day")).AddHours(20), [], description: Text(task, "note"), scheduledAt: Boundary(Text(task, "day")).AddHours(9));
            if (Int(task, "done") == 1)
            {
                work.Start(new(actor, now, work.Version, "Демонстрация выполненной работы"));
                work.Submit(null, [], new(actor, now, work.Version, "Работа сдана"));
                work.Accept(new(reviewer.Id, now, work.Version, "Независимая приёмка"));
            }
            Add(work);
            Add(new Notification(Id(16, Int(task, "id")), actor, work.Id, "Назначена работа: " + title));
        }
        var branchIds = branches.Select(x => Id(5, Int(x, "id"))).ToArray();
        for (var month = 3; month <= 10; month++)
        {
            var job = new BackgroundJob(Id(17, month), actor, true);
            calculations.Stage(new(job.Id, branchIds, new(Boundary($"2026-{month:00}-01"), Boundary($"2026-{month + 1:00}-01")), null, now));
            Add(job);
        }
        await unitOfWork.CommitAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
