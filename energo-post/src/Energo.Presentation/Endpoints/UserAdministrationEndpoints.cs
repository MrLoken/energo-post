using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Energo.Application.Modules.Access;
using Energo.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class UserAdministrationEndpoints
{
    public static void MapUserAdministrationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/users").RequireAuthorization();
        group.WithAccessCommandErrors();

        group.MapGet("", ListAsync).WithName("listUsers");
        group.MapPost("", CreateAsync).WithName("createUser").Accepts<UserCreateRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getUser");
        group.MapPut("/{id}", UpdateAsync).WithName("updateUser").Accepts<UserUpdateRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveUser").Accepts<UserArchiveRequest>("application/json");
        group.MapPost("/{id}/reset-password", ResetPasswordAsync).WithName("resetPassword").Accepts<UserResetPasswordRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, AccessDirectory directory)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await directory.ListUsersAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, UserAdministration users) =>
        Reply(http, await users.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, UserAdministration users, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserCreateRequest>(http);
        if (!ValidEmail(request.Email) || !ValidName(request.DisplayName) || !ValidPassword(request.InitialPassword)
            || request.Kind is not ("human" or "service"))
            throw InvalidRequest();

        var user = await users.CreateAsync(CommandKey(http, request, fingerprint), request.Email!, request.DisplayName!,
            request.Kind == "service", request.InitialPassword!, http.RequestAborted);
        return Reply(http, user, created: true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, UserAdministration users, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserUpdateRequest>(http);
        if (!ValidEmail(request.Email) || !ValidName(request.DisplayName)) throw InvalidRequest();
        var user = await users.UpdateAsync(ResourceId(id), ExpectedVersion(http), CommandKey(http, request, fingerprint),
            request.Email!, request.DisplayName!, http.RequestAborted);
        return Reply(http, user);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, UserAdministration users, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var user = await users.ArchiveAsync(ResourceId(id), ExpectedVersion(http), CommandKey(http, request, fingerprint),
            request.Reason, http.RequestAborted);
        return Reply(http, user);
    }

    private static async Task<IResult> ResetPasswordAsync(HttpContext http, string id, UserAdministration users, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserResetPasswordRequest>(http);
        if (!ValidPassword(request.NewPassword)) throw InvalidRequest();
        await users.ResetPasswordAsync(ResourceId(id), ExpectedVersion(http), CommandKey(http, request, fingerprint),
            request.NewPassword!, http.RequestAborted);
        return Results.NoContent();
    }

    private static bool ValidEmail(string? email) => email is { Length: <= 256 } && new EmailAddressAttribute().IsValid(email);
    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.EnumerateRunes().Count() <= 500;
    private static bool ValidPassword(string? password) => password is not null && password.EnumerateRunes().Count() is >= 12 and <= 128;
    private static IResult Reply(HttpContext http, ManagedUser user, bool created = false)
    {
        http.Response.Headers.ETag = ETag(user.Version);
        var response = Map(user);
        return created ? Results.Created($"/api/v1/users/{user.Id:D}", response) : Results.Ok(response);
    }

    private static SessionUserResponse Map(ManagedUser user) =>
        new(user.Id, user.Version.ToString(CultureInfo.InvariantCulture),
            user.DisplayName, user.Email, user.IsService ? "service" : "human", user.IsActive);
}
