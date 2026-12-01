using Energo.Application.Modules.Calculation;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Exchange;
using Energo.Application.Modules.Registry;
using Energo.Presentation.Identity;
using Energo.Presentation.Endpoints;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Energo.Presentation;
public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(this IServiceCollection services, string issuer, string audience, string signingKey)
    {
        if (Encoding.UTF8.GetByteCount(signingKey) < 32) throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 UTF-8 bytes.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        services.AddSingleton(new SessionTokens(issuer, audience, key));
        services.AddScoped<SessionService>();
        services.AddScoped<CurrentAccess>();
        services.AddSingleton(new AccessCommandFingerprint(HMACSHA256.HashData(key.Key, "energo.user-command.v1"u8)));
        services.AddScoped<UserAdministration>();
        services.AddScoped<RoleAdministration>();
        services.AddScoped<AccessDirectory>();
        services.AddScoped<RegionService>();
        services.AddScoped<BranchDirectory>();
        services.AddScoped<Spaces>();
        services.AddScoped<Occupancies>();
        services.AddScoped<EquipmentService>();
        services.AddScoped<Energo.Application.Modules.Maintenance.WorkOrders>();
        services.AddScoped<Energo.Application.Modules.Maintenance.Notifications>();
        services.AddScoped<MeteringPointService>();
        services.AddScoped<ScopedRoleAccess>();
        services.AddScoped<MeteringAccess>();
        services.AddScoped<MeterService>();
        services.AddScoped<InstallationService>();
        services.AddScoped<ReadingService>();
        services.AddScoped<PeriodVolumeService>();
        services.AddScoped<TariffService>();
        services.AddScoped<TariffAssignmentService>();
        services.AddScoped<AllocationService>();
        services.AddScoped<AnomalyRuleDirectory>();
        services.AddScoped<AnomalyJournal>();
        services.AddScoped<CalculationRuns>();
        services.AddScoped<PublishedConsumption>();
        services.AddScoped<CustomizationAccess>();
        services.AddScoped<CatalogService>();
        services.AddScoped<BranchSchemas>();
        services.AddScoped<MonthlyOverview>();
        services.AddScoped<CatalogEntries>();
        services.AddScoped<UnitService>();
        services.AddScoped<ResourceService>();
        services.AddScoped<Capabilities>();
        services.AddScoped<IntegrationTokens>();
        services.AddSingleton(new DirectoryCursor(HMACSHA256.HashData(key.Key, "energo.access-directory.v1"u8)));
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentActor, HttpCurrentActor>();
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            o.SerializerOptions.PropertyNameCaseInsensitive = false;
        });
        services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
        {
            c.ProblemDetails.Extensions["traceId"] = c.HttpContext.TraceIdentifier;
            c.ProblemDetails.Extensions.TryAdd("code", "requestFailed");
        });
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = true;
            o.TokenValidationParameters = new()
            {
                ValidateIssuer = true, ValidIssuer = issuer, ValidateAudience = true, ValidAudience = audience,
                ValidateLifetime = true, ValidateIssuerSigningKey = true,
                IssuerSigningKey = key, ClockSkew = TimeSpan.Zero, ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
            };
            o.Events = new JwtBearerEvents
            {
                OnMessageReceived = IntegrationAuthentication.ReceiveAsync,
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    context.Response.Headers.WWWAuthenticate = "Bearer";
                    context.Response.Headers["X-Trace-Id"] = context.HttpContext.TraceIdentifier;
                    var code = context.AuthenticateFailure is null ? "unauthenticated" : "sessionExpired";
                    await Results.Problem(statusCode: 401, title: "Authentication required.",
                        extensions: new Dictionary<string, object?> { ["code"] = code })
                        .ExecuteAsync(context.HttpContext);
                },
                OnTokenValidated = async context =>
                {
                    if (!Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                        || !Guid.TryParse(context.Principal?.FindFirstValue(SessionTokens.FamilyClaim), out var familyId)
                        || !await context.HttpContext.RequestServices.GetRequiredService<SessionService>()
                            .IsCurrentAsync(familyId, userId, context.HttpContext.RequestAborted))
                    {
                        context.Fail("Session expired.");
                    }
                }
            };
        });
        services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }
}
