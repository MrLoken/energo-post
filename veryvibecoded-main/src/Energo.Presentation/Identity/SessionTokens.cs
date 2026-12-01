using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Energo.Application.Modules.Access;
using Microsoft.IdentityModel.Tokens;

namespace Energo.Presentation.Identity;

internal sealed class SessionTokens(string issuer, string audience, SymmetricSecurityKey key)
{
    internal const string FamilyClaim = "energo_session";

    internal string Issue(IssuedSession session)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, session.User.Id.ToString("D")),
            new Claim(FamilyClaim, session.FamilyId.ToString("D"))
        };
        var jwt = new JwtSecurityToken(issuer, audience, claims, expires: session.AccessExpiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
}
