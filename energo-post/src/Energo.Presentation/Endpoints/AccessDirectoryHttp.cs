using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Microsoft.AspNetCore.Http;

namespace Energo.Presentation.Endpoints;

internal static class AccessDirectoryHttp
{
    internal static (DirectoryFilters Filters, string? Cursor) Parse(IQueryCollection query, params string[] additionalFilters)
    {
        foreach (var (key, values) in query)
        {
            if (key is not ("cursor" or "limit" or "sort" or "branchId" or "regionId" or "q" or "archived") && !additionalFilters.Contains(key, StringComparer.Ordinal))
                throw new AccessCommandException("unsupportedFilter", "Unknown directory filter.");
            if (values.Count != 1) throw AccessCommandHttp.InvalidRequest();
        }

        var cursor = Value(query, "cursor");
        var search = Value(query, "q");
        if (cursor is { Length: < 1 or > 500 })
            throw new AccessCommandException("cursorInvalid", "Invalid cursor.");
        if (search is not null && search.EnumerateRunes().Count() is < 1 or > 500)
            throw AccessCommandHttp.InvalidRequest();
        var sort = Value(query, "sort") switch
        {
            null or "createdAt" => DirectorySort.Created,
            "-createdAt" => DirectorySort.Newest,
            "id" => DirectorySort.Id,
            _ => throw AccessCommandHttp.InvalidRequest()
        };
        var archived = Value(query, "archived") switch
        {
            null or "false" => false,
            "true" => true,
            _ => throw AccessCommandHttp.InvalidRequest()
        };
        var requestedLimit = Value(query, "limit");
        var limit = 50;
        if (requestedLimit is not null && (!int.TryParse(requestedLimit, NumberStyles.None, CultureInfo.InvariantCulture, out limit)
            || limit is < 1 or > 200))
            throw AccessCommandHttp.InvalidRequest();

        return (new(limit, sort, FilterId(query, "branchId"), FilterId(query, "regionId"), search, archived), cursor);
    }

    internal static IResult Reply<T>(HttpContext http, T[] items, string? nextCursor)
    {
        var response = new { items, nextCursor };
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response));
        http.Response.Headers.ETag = $"\"{Convert.ToHexString(hash)}\"";
        return Results.Ok(response);
    }

    internal static Guid? FilterId(IQueryCollection query, string key) =>
        Value(query, key) is { } text ? AccessCommandHttp.ResourceId(text) : null;

    internal static string? Value(IQueryCollection query, string key) =>
        query.TryGetValue(key, out var values) ? values[0] : null;
}
