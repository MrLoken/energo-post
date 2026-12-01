using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.CalculationRunEndpoints;
namespace Energo.Presentation.Endpoints;
public static class OverviewEndpoints
{
    public static void MapOverviewEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGroup("/api/v1/analytics").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication())
            .MapPost("/overview",ReadAsync).WithName("queryOverview").Accepts<AnalyticsQueryRequest>("application/json");
    }
    private static async Task<IResult> ReadAsync(HttpContext h,MonthlyOverview service)
    {
        var r=await BodyAsync<AnalyticsQueryRequest>(h);
        if(r.BranchIds is not {Length:<=200} branches||r.ResourceIds is not {Length:<=200} resources||branches.Contains(Guid.Empty)||resources.Contains(Guid.Empty)||branches.Distinct().Count()!=branches.Length||resources.Distinct().Count()!=resources.Length||r.Period is null)throw InvalidRequest();
        if(r.Granularity!="month"||r.GroupBy!="branch"||r.ComparisonPeriod is not null||!r.IncludeEstimated)throw new AccessCommandException("unsupportedFilter","The live overview supports monthly branch rows with estimated data; compare periods through separate queries.");
        var from=BranchHistoryEndpoints.Timestamp(r.Period.From);var to=BranchHistoryEndpoints.Timestamp(r.Period.To);if(to<=from)throw InvalidRequest();
        try{
            var a=await service.ReadAsync(branches,resources,r.RegionId,new(from,to),h.RequestAborted);
            var response=new{rows=a.Rows.Select(row=>new{row.BranchId,row.RegionId,row.ResourceId,period=new{row.From,row.To},consumption=Metric(row.Consumption),cost=Metric(row.Cost),perSquareMeter=Metric(row.PerSquareMeter),perVisitor=Metric(row.PerVisitor),absoluteChange=Metric(row.AbsoluteChange),percentChange=Metric(row.PercentChange),peerGroupId=(string?)null}).ToArray(),quality=Quality(a.Quality),a.Warnings};
            h.Response.Headers.ETag="\""+Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response)))+"\"";return Results.Ok(response);
        }catch(DomainException e){throw new AccessCommandException("invalidMeteringData",e.Message);}
    }
}
