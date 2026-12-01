using System.Globalization;
using Energo.Application.Modules.Maintenance;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/notifications").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication());
        group.MapGet("", async (HttpContext http, Notifications service) =>
        {
            var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
            var page = await service.ListAsync(filters, cursor, http.RequestAborted);
            return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
        }).WithName("listNotifications");
        group.MapPost("/{id}/read", async (HttpContext http, string id, Notifications service, AccessCommandFingerprint fingerprint) =>
        {
            if (await http.Request.Body.ReadAsync(new byte[1], http.RequestAborted) != 0) throw InvalidRequest();
            var result = await service.MarkReadAsync(ResourceId(id), ExpectedVersion(http), CommandKey(http, new { }, fingerprint, true), http.RequestAborted);
            http.Response.Headers.ETag = ETag(result.Version);
            return Results.Ok(Map(result));
        }).WithName("markNotificationRead");
    }
    private static NotificationResponse Map(NotificationView value) => new(value.Id, value.Version.ToString(CultureInfo.InvariantCulture), value.Title,
        value.Body, value.TargetType, value.TargetId, value.CreatedAt, value.ReadAt);
}
