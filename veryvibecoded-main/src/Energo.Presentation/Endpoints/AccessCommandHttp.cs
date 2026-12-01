using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Contracts;
using Energo.Domain.Modules.Access;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Energo.Presentation.Endpoints;

internal static class AccessCommandHttp
{
    internal static RouteGroupBuilder WithAccessCommandErrors(this RouteGroupBuilder group)
    {
        return group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers["X-Trace-Id"] = http.TraceIdentifier;
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                return await next(context);
            }
            catch (AccessCommandException exception)
            {
                if (exception.Code == "operationInProgress") http.Response.Headers.RetryAfter = "1";
                var status = exception.Code switch
                {
                    "schemaValidationFailed" or "unsupportedFilter" or "cursorInvalid" or "cursorExpired" => 400,
                    "unauthenticated" => 401,
                    "permissionDenied" or "differentActorRequired" => 403,
                    "resourceNotFound" => 404,
                    "versionConflict" => 412,
                    "incompatibleUserKind" or "invalidWorkOrder" or "invalidAnomalyRule" => 422,
                    "preconditionRequired" => 428,
                    "invalidUserData" or "immutableField" or "invalidTokenLifetime" or "invalidUnit" or "invalidFieldValue" or "invalidBranchData" or "invalidAttendance" or "invalidMeteringData" => 422,
                    _ => 409
                };
                return Problem(http, status, exception.Code, exception.Message, exception.CurrentVersion);
            }
            catch (JsonException)
            {
                return Problem(http, 400, "schemaValidationFailed", "Invalid JSON request.");
            }
        });
    }

    internal static async Task<T> BodyAsync<T>(HttpContext http) where T : class
    {
        if (!http.Request.HasJsonContentType()) throw InvalidRequest();
        return await http.Request.ReadFromJsonAsync<T>(http.RequestAborted) ?? throw InvalidRequest();
    }

    internal static AccessCommandKey CommandKey<T>(HttpContext http, T request, AccessCommandFingerprint fingerprint, bool canonical = false)
    {
        var values = http.Request.Headers["Idempotency-Key"];
        if (values.Count != 1 || !Guid.TryParseExact(values[0], "D", out var id)) throw InvalidRequest();
        return new(id, canonical ? fingerprint.CalculateCanonical(request) : fingerprint.Calculate(request));
    }

    internal static long ExpectedVersion(HttpContext http)
    {
        var values = http.Request.Headers.IfMatch;
        if (values.Count == 0)
            throw new AccessCommandException("preconditionRequired", "If-Match is required.");
        if (values.Count != 1 || values[0] is not { Length: >= 3 } tag || tag[0] != '"' || tag[^1] != '"'
            || !long.TryParse(tag.AsSpan(1, tag.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || version <= 0 || tag != ETag(version))
            throw InvalidRequest();
        return version;
    }

    internal static Guid ResourceId(string id) => Guid.TryParseExact(id, "D", out var value) && value != Guid.Empty ? value : throw InvalidRequest();
    internal static string ETag(long version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";
    internal static AccessCommandException InvalidRequest() => new("schemaValidationFailed", "Invalid access request.");

    internal static bool TryTimestamp(string? text, out DateTimeOffset expiry)
    {
        expiry = default;
        return text is { Length: >= 20 } && (text[10] is 'T' or 't')
            && ((text[^1] is 'Z' or 'z') || (text[^6] is '+' or '-') && text[^3] == ':')
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out expiry);
    }

    internal static AccessScope ParseScope(RoleScopeRequest? request) => request switch
    {
        { Kind: "network", RegionId: null, BranchIds: [] } => AccessScope.Network(),
        { Kind: "region", RegionId: { } region, BranchIds: [] } when region != Guid.Empty => AccessScope.Region(region),
        { Kind: "branches", RegionId: null, BranchIds: { Length: >= 1 and <= 200 } branches }
            when !branches.Contains(Guid.Empty) && branches.Distinct().Count() == branches.Length => AccessScope.Branches(branches),
        _ => throw InvalidRequest()
    };

    private static IResult Problem(HttpContext http, int status, string code, string title, long? version = null)
    {
        var fields = new Dictionary<string, object?> { ["code"] = code, ["traceId"] = http.TraceIdentifier };
        if (version is { } current) fields["currentVersion"] = current.ToString(CultureInfo.InvariantCulture);
        return Results.Problem(title: title, statusCode: status, extensions: fields);
    }
}

internal sealed class AccessCommandFingerprint(byte[] key)
{
    internal string Calculate<T>(T request) =>
        Convert.ToHexString(HMACSHA256.HashData(key, JsonSerializer.SerializeToUtf8Bytes(request)));

    internal string CalculateCanonical<T>(T request)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            WriteCanonical(writer, JsonSerializer.SerializeToElement(request));
        return Convert.ToHexString(HMACSHA256.HashData(key, buffer.WrittenSpan));
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

}
