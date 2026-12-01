using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Contracts;
using Energo.Domain.Modules.Metering;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;

namespace Energo.Presentation.Endpoints;

public static class ReadingEndpoints
{
    public static void MapReadingEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/readings").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listReadings");
        group.MapPost("", CreateAsync).WithName("createReading").Accepts<ReadingRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getReading");
        group.MapPost("/{id}/correct", CorrectAsync).WithName("correctReading").Accepts<ReadingCorrectionRequest>("application/json");
        group.MapPost("/{id}/decide", DecideAsync).WithName("decideReading").Accepts<ObservationDecisionRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, ReadingService service)
    {
        var query = http.Request.Query;
        var (directory, cursor) = AccessDirectoryHttp.Parse(query, "installationId", "registerId", "from", "to", "state");
        DateTimeOffset? from = AccessDirectoryHttp.Value(query, "from") is { } start ? Timestamp(start) : null;
        DateTimeOffset? to = AccessDirectoryHttp.Value(query, "to") is { } end ? Timestamp(end) : null;
        if (from >= to) throw InvalidRequest();
        ObservationState? state = AccessDirectoryHttp.Value(query, "state") switch
        {
            null => null,
            "accepted" => ObservationState.Accepted,
            "pendingConfirmation" => ObservationState.Pending,
            "rejected" => ObservationState.Rejected,
            "superseded" => ObservationState.Superseded,
            _ => throw InvalidRequest()
        };
        var filters = new ReadingFilters(directory, AccessDirectoryHttp.FilterId(query, "installationId"),
            AccessDirectoryHttp.FilterId(query, "registerId"), from, to, state);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, ReadingService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, ReadingService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ReadingRequest>(http);
        if (request.InstallationId == Guid.Empty || request.RegisterId == Guid.Empty || request.ExternalIds is not { Length: <= 200 })
            throw InvalidRequest();
        var external = request.ExternalIds.Select(x => new ReadingExternalId(
            BranchEndpoints.RequiredText(x?.Source, 80).Trim(), BranchEndpoints.RequiredText(x?.Value, 200).Trim())).ToArray();
        if (external.Distinct().Count() != external.Length) throw InvalidRequest();
        var input = new ReadingInput(request.InstallationId, request.RegisterId, Timestamp(request.MeasuredAt), ReadQuantity(request.Value),
            ParseSource(request.Source), request.SourceReference is null ? null : BranchEndpoints.RequiredText(request.SourceReference, 500),
            Files(request.FileIds), external);
        return Reply(http, await service.CreateAsync(input, CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted), true);
    }

    private static async Task<IResult> CorrectAsync(HttpContext http, string id, ReadingService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ReadingCorrectionRequest>(http);
        var input = new ReadingCorrection(Timestamp(request.MeasuredAt), ReadQuantity(request.Value),
            BranchEndpoints.RequiredText(request.Reason, 500), Files(request.FileIds));
        return Reply(http, await service.CorrectAsync(ResourceId(id), ExpectedVersion(http), input,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> DecideAsync(HttpContext http, string id, ReadingService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ObservationDecisionRequest>(http);
        if (request.Decision is not ("confirm" or "reject")) throw InvalidRequest();
        return Reply(http, await service.DecideAsync(ResourceId(id), ExpectedVersion(http), request.Decision == "confirm",
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    internal static Guid[] Files(Guid[]? files) =>
        files is { Length: <= 200 } && !files.Contains(Guid.Empty) && files.Distinct().Count() == files.Length
            ? files : throw InvalidRequest();

    internal static decimal ReadQuantity(string? value)
    {
        var parsed = FieldValueHttp.ReadDecimal(value);
        return parsed >= 0 ? parsed : throw InvalidRequest();
    }

    private static IResult Reply(HttpContext http, ReadingView reading, bool created = false)
    {
        http.Response.Headers.ETag = ETag(reading.Version);
        var response = Map(reading);
        return created ? Results.Created($"/api/v1/readings/{reading.Id:D}", response) : Results.Ok(response);
    }

    internal static ObservationSource ParseSource(string? source) => source switch
    {
        "manual" => ObservationSource.Manual,
        "import" => ObservationSource.Import,
        "integration" => ObservationSource.Integration,
        "recognition" => ObservationSource.ConfirmedRecognition,
        _ => throw InvalidRequest()
    };

    internal static string SourceText(ObservationSource source) => source switch
    {
        ObservationSource.Manual => "manual",
        ObservationSource.Import => "import",
        ObservationSource.Integration => "integration",
        ObservationSource.ConfirmedRecognition => "recognition",
        _ => throw new InvalidOperationException("Unknown reading source.")
    };

    internal static string StateText(ObservationState state) => state switch
    {
        ObservationState.Accepted or ObservationState.Estimated => "accepted",
        ObservationState.Pending => "pendingConfirmation",
        ObservationState.Rejected => "rejected",
        ObservationState.Superseded => "superseded",
        _ => throw new InvalidOperationException("Unknown reading state.")
    };

    private static ReadingResponse Map(ReadingView reading) => new(reading.Id, reading.Version.ToString(CultureInfo.InvariantCulture),
        reading.InstallationId, reading.RegisterId, reading.MeasuredAt, reading.Value.ToString("0.############", CultureInfo.InvariantCulture),
        SourceText(reading.Source), reading.SourceReference, reading.FileIds, reading.ExternalIds.Select(x => new ExternalIdRequest(x.Source, x.Value)).ToArray(),
        reading.CreatedAt, reading.UpdatedAt, reading.Archived, StateText(reading.State), new(reading.Number, reading.SupersedesId, reading.Reason, reading.CreatedAt, reading.AuthorId));
}
