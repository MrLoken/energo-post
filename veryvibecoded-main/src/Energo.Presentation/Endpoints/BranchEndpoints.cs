using System.Globalization;
using System.Text;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class BranchEndpoints
{
    public static void MapBranchEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/branches").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapBranchHistoryEndpoints();
        group.MapGet("", ListAsync).WithName("listBranches");
        group.MapPost("", CreateAsync).WithName("createBranch").Accepts<BranchCreateRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getBranch");
        group.MapPut("/{id}", UpdateAsync).WithName("updateBranch").Accepts<BranchUpdateRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveBranch").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, BranchDirectory branches)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await branches.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, BranchDirectory branches) =>
        Reply(http, await branches.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, BranchDirectory branches, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<BranchCreateRequest>(http);
        var code = RequiredText(request.Code, 50);
        if (request.OperationFrom is not { } from || request.RegionId == Guid.Empty || request.ExternalIds is not { Length: <= 200 })
            throw InvalidRequest();
        var entry = Editable(request.Name, request.Address, request.TypeId, request.Floors,
            request.ResponsibleUserIds, request.PhotoFileIds, request.DocumentFileIds, request.Fields);
        var parameters = Parameters(request.RegionId, request.Area, request.Timezone, request.OpeningHours);
        var external = request.ExternalIds.Select(x => new BranchExternalId(RequiredText(x?.Source, 80).Trim(),
            RequiredText(x?.Value, 200).Trim())).ToArray();
        if (external.Distinct().Count() != external.Length) throw InvalidRequest();
        var result = await branches.CreateAsync(code, entry, parameters, from, request.OperationTo, external,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result, true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, BranchDirectory branches, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<BranchUpdateRequest>(http);
        var entry = Editable(request.Name, request.Address, request.TypeId, request.Floors,
            request.ResponsibleUserIds, request.PhotoFileIds, request.DocumentFileIds, request.Fields);
        var result = await branches.UpdateAsync(ResourceId(id), ExpectedVersion(http), entry,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, BranchDirectory branches, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var result = await branches.ArchiveAsync(ResourceId(id), ExpectedVersion(http), RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static BranchEditable Editable(string? name, BranchAddressRequest? address, Guid type, int floors, Guid[]? users,
        Guid[]? photos, Guid[]? documents, Dictionary<Guid, JsonElement>? fields)
    {
        if (type == Guid.Empty || floors is < 1 or > 300 || address is null) throw InvalidRequest();
        var postal = RequiredText(address.PostalCode, 20);
        var region = RequiredText(address.Region, 500);
        var locality = RequiredText(address.Locality, 500);
        var street = RequiredText(address.Street, 500);
        var building = RequiredText(address.Building, 500);
        decimal? latitude = address.Latitude is null ? null : FieldValueHttp.ReadDecimal(address.Latitude);
        decimal? longitude = address.Longitude is null ? null : FieldValueHttp.ReadDecimal(address.Longitude);
        var location = ValidateDomain(() => new Address(postal, region, locality, street, building, latitude, longitude));
        return new(RequiredText(name, 500), location, type, floors, Ids(users), Ids(photos), Ids(documents), FieldValueHttp.Read(fields));
    }

    internal static BranchParameters Parameters(Guid region, string? areaText, string? timezone, ScheduleRequest? schedule)
    {
        var zone = RequiredText(timezone, 80);
        if (!TimeZoneInfo.TryConvertIanaIdToWindowsId(zone, out _) || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
            throw new AccessCommandException("invalidBranchData", "An IANA timezone is required.");
        var area = FieldValueHttp.ReadDecimal(areaText);
        if (area < 0 || schedule?.Weekly is not { Length: <= 28 } weekly || schedule.Exceptions is not { Length: <= 366 } exceptions)
            throw InvalidRequest();
        var intervals = weekly.Select(ReadInterval).ToArray();
        var details = exceptions.Select(x =>
        {
            if (x?.Date is not { } date || x.Closed is not { } closed || x.Intervals is not { Length: <= 10 } slots)
                throw InvalidRequest();
            return new ScheduleException(date, closed, slots.Select(ReadInterval).ToArray());
        }).ToArray();
        return ValidateDomain(() => new BranchParameters(region, area, zone, intervals, details));
    }

    private static OpeningInterval ReadInterval(ScheduleDayRequest? item)
    {
        if (item?.Weekday is not (>= 1 and <= 7) || item.EndsNextDay is not { } next
            || !TimeOnly.TryParseExact(item.OpensAt, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            || !TimeOnly.TryParseExact(item.ClosesAt, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            throw InvalidRequest();
        return ValidateDomain(() => new OpeningInterval((DayOfWeek)(item.Weekday.Value % 7), start, end, next));
    }

    private static Guid[] Ids(Guid[]? ids) => ids is { Length: <= 200 } && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Length
        ? ids : throw InvalidRequest();

    internal static string RequiredText(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.EnumerateRunes().Count() <= max
        ? text : throw InvalidRequest();

    private static T ValidateDomain<T>(Func<T> validate)
    {
        try { return validate(); }
        catch (DomainException e) { throw new AccessCommandException("invalidBranchData", e.Message); }
    }

    private static IResult Reply(HttpContext http, BranchView branch, bool created = false)
    {
        http.Response.Headers.ETag = ETag(branch.Version);
        var response = Map(branch);
        return created ? Results.Created($"/api/v1/branches/{branch.Id:D}", response) : Results.Ok(response);
    }

    private static BranchResponse Map(BranchView branch)
    {
        var a = branch.Address;
        return new(branch.Id, branch.Version.ToString(CultureInfo.InvariantCulture), branch.Code, branch.Name,
            new(a.PostalCode, a.Region, a.Locality, a.Street, a.Building, Format(a.Latitude), Format(a.Longitude)), branch.RegionId,
            branch.TypeId, Format(branch.Area)!, branch.Floors, branch.Timezone, Schedule(branch.Weekly, branch.Exceptions),
            branch.ResponsibleUserIds, branch.OperationFrom, branch.OperationTo, branch.PhotoFileIds, branch.DocumentFileIds,
            branch.Fields.ToDictionary(x => x.Key, x => FieldValueHttp.Write(x.Value)), branch.ExternalIds.Select(x => new ExternalIdRequest(x.Source, x.Value)).ToArray(),
            branch.CreatedAt, branch.UpdatedAt, branch.Archived);
    }

    internal static ScheduleRequest Schedule(OpeningInterval[] weekly, ScheduleException[] exceptions) =>
        new(weekly.Select(Map).ToArray(), exceptions.Select(x => new ScheduleExceptionRequest(x.Date, x.Closed, x.Intervals.Select(Map).ToArray())).ToArray());

    private static string? Format(decimal? value) => value?.ToString("0.############", CultureInfo.InvariantCulture);

    private static ScheduleDayRequest Map(OpeningInterval item) => new(item.Day == DayOfWeek.Sunday ? 7 : (int)item.Day,
        item.Opens.ToString("HH:mm", CultureInfo.InvariantCulture), item.Closes.ToString("HH:mm", CultureInfo.InvariantCulture), item.EndsNextDay);
}
