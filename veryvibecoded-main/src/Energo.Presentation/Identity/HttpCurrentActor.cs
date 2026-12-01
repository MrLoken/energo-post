using System.Security.Claims;
using Energo.Application.Abstractions;
using Microsoft.AspNetCore.Http;
namespace Energo.Presentation.Identity;
internal sealed class HttpCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;
    public Guid? IntegrationTokenId => Guid.TryParse(
        accessor.HttpContext?.User.FindFirstValue(IntegrationAuthentication.TokenIdClaim), out var tokenId) ? tokenId : null;
    public Guid? UserId => Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
