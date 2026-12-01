using System.Globalization;
using Energo.Application.Modules.Maintenance;
using Energo.Contracts;
using Energo.Domain.Modules.Maintenance;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class WorkOrderEndpoints
{
    public static void MapWorkOrderEndpoints(this IEndpointRouteBuilder routes)
    {
        var calendar = routes.MapGroup("/api/v1/calendar").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication());
        calendar.MapGet("", CalendarAsync).WithName("getCalendar");
        var group = routes.MapGroup("/api/v1/work-orders").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listWorkOrders");
        group.MapGet("/{id}", async (HttpContext http, string id, WorkOrders service) => Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted))).WithName("getWorkOrder");
        group.MapPost("", CreateAsync).WithName("createWorkOrder").Accepts<WorkOrderRequest>("application/json");
        foreach (var action in new[] { "start", "accept", "return", "cancel", "archive" })
        {
            var operation = action + "WorkOrder";
            group.MapPost("/{id}/" + action, async (HttpContext http, string id, WorkOrders service, AccessCommandFingerprint fingerprint) =>
            {
                var request = await BodyAsync<UserArchiveRequest>(http);
                return Reply(http, await service.ActAsync(ResourceId(id), ExpectedVersion(http), operation,
                    Text(request.Reason, action == "archive" ? 2000 : 500), CommandKey(http, request, fingerprint, true), http.RequestAborted));
            }).WithName(operation).Accepts<UserArchiveRequest>("application/json");
        }
        group.MapPost("/{id}/submit", SubmitAsync).WithName("submitWorkOrder").Accepts<WorkSubmissionRequest>("application/json");
        group.MapPost("/{id}/assign", AssignAsync).WithName("assignWorkOrder").Accepts<WorkAssignmentRequest>("application/json");
        group.MapPost("/{id}/reschedule", RescheduleAsync).WithName("rescheduleWorkOrder").Accepts<WorkRescheduleRequest>("application/json");
    }
    private static async Task<IResult> CalendarAsync(HttpContext http, WorkOrders service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query, "from", "to");
        var from = AccessDirectoryHttp.Value(http.Request.Query, "from"); var to = AccessDirectoryHttp.Value(http.Request.Query, "to");
        var page = await service.CalendarAsync(filters, from is null ? null : Timestamp(from), to is null ? null : Timestamp(to), cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(x => new CalendarItemResponse(x.WorkOrderId, x.BranchId, x.Title,
            x.ScheduledAt, x.DueAt, State(x.Status), x.Overdue)).ToArray(), page.NextCursor);
    }
    private static async Task<IResult> ListAsync(HttpContext http, WorkOrders service)
    {
        var (directory, cursor) = AccessDirectoryHttp.Parse(http.Request.Query, "status", "assigneeId", "from", "to");
        var state = AccessDirectoryHttp.Value(http.Request.Query, "status");
        WorkState? status = state is null ? null : Enum.GetValues<WorkState>().Cast<WorkState?>().SingleOrDefault(x => State(x!.Value) == state) ?? throw InvalidRequest();
        var from = AccessDirectoryHttp.Value(http.Request.Query, "from"); var to = AccessDirectoryHttp.Value(http.Request.Query, "to");
        var page = await service.ListAsync(new(directory, status, AccessDirectoryHttp.FilterId(http.Request.Query, "assigneeId"),
            from is null ? null : Timestamp(from), to is null ? null : Timestamp(to)), cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }
    private static async Task<IResult> CreateAsync(HttpContext http, WorkOrders service, AccessCommandFingerprint fingerprint)
    {
        var r = await BodyAsync<WorkOrderRequest>(http);
        if (r.BranchId == Guid.Empty || r.WorkTypeId == Guid.Empty || r.EquipmentId == Guid.Empty || r.AssigneeId == Guid.Empty || r.ContractorId == Guid.Empty
            || r.Checklist is not { Length: <= 200 } items || items.Any(x => x is null || x.Id == Guid.Empty) || items.Select(x => x.Id).Distinct().Count() != items.Length) throw InvalidRequest();
        var input = new WorkOrderInput(r.BranchId, r.EquipmentId, r.WorkTypeId, Text(r.Title), Text(r.Description, 10000), Timestamp(r.ScheduledAt), Timestamp(r.DueAt),
            r.AssigneeId, r.ContractorId, items.Select(x => new ChecklistItem(x.Id, Text(x.Label), x.Required, false)).ToArray(), Cost(r.PlannedCost), FieldValueHttp.Read(r.Fields));
        return Reply(http, await service.CreateAsync(input, CommandKey(http, r, fingerprint, true), http.RequestAborted), true);
    }
    private static async Task<IResult> SubmitAsync(HttpContext http, string id, WorkOrders service, AccessCommandFingerprint fingerprint)
    {
        var r = await BodyAsync<WorkSubmissionRequest>(http);
        if (r.Answers is not { Length: <= 200 } answers || answers.Any(x => x is null || x.ItemId == Guid.Empty)
            || answers.Select(x => x.ItemId).Distinct().Count() != answers.Length || r.FileIds is not { Length: <= 200 } files
            || files.Contains(Guid.Empty) || files.Distinct().Count() != files.Length) throw InvalidRequest();
        var comments = answers.ToDictionary(x => x.ItemId, x => x.Comment is null ? null : Text(x.Comment));
        return Reply(http, await service.SubmitAsync(ResourceId(id), ExpectedVersion(http), answers.ToDictionary(x => x.ItemId, x => x.Done), files,
            Cost(r.ActualCost), Text(r.Comment), comments, CommandKey(http, r, fingerprint, true), http.RequestAborted));
    }
    private static async Task<IResult> AssignAsync(HttpContext http, string id, WorkOrders service, AccessCommandFingerprint fingerprint)
    {
        var r = await BodyAsync<WorkAssignmentRequest>(http);
        if (r.AssigneeId == Guid.Empty || r.ContractorId == Guid.Empty) throw InvalidRequest();
        return Reply(http, await service.AssignAsync(ResourceId(id), ExpectedVersion(http), r.AssigneeId, r.ContractorId,
            Text(r.Reason), CommandKey(http, r, fingerprint, true), http.RequestAborted));
    }
    private static async Task<IResult> RescheduleAsync(HttpContext http, string id, WorkOrders service, AccessCommandFingerprint fingerprint)
    {
        var r = await BodyAsync<WorkRescheduleRequest>(http);
        return Reply(http, await service.RescheduleAsync(ResourceId(id), ExpectedVersion(http), Timestamp(r.ScheduledAt), Timestamp(r.DueAt),
            Text(r.Reason), CommandKey(http, r, fingerprint, true), http.RequestAborted));
    }
    private static string Text(string? value, int max = 500) => BranchEndpoints.RequiredText(value, max);
    private static DateTimeOffset Timestamp(string? value) => TryTimestamp(value, out var time) ? time.ToUniversalTime() : throw InvalidRequest();
    private static decimal? Cost(string? value)
    { if (value is null) return null; var number = FieldValueHttp.ReadDecimal(value); return number >= 0 ? number : throw InvalidRequest(); }
    private static string? Decimal(decimal? value) => value?.ToString("0.############", CultureInfo.InvariantCulture);
    private static string State(WorkState state) => state switch
    { WorkState.Planned => "planned", WorkState.InProgress => "inProgress", WorkState.AwaitingAcceptance => "awaitingAcceptance", WorkState.Accepted => "accepted", WorkState.Cancelled => "cancelled", _ => throw new InvalidOperationException() };
    private static IResult Reply(HttpContext http, WorkOrderView work, bool created = false)
    { http.Response.Headers.ETag = ETag(work.Version); return created ? Results.Created($"/api/v1/work-orders/{work.Id:D}", Map(work)) : Results.Ok(Map(work)); }
    private static WorkOrderResponse Map(WorkOrderView w) => new(w.Id, w.Version.ToString(CultureInfo.InvariantCulture), w.BranchId, w.EquipmentId, w.WorkTypeId,
        w.Title, w.Description, w.ScheduledAt, w.DueAt, w.AssigneeId, w.ContractorId, w.Checklist.Select(x => new WorkChecklistItem(x.Id, x.Label, x.Required)).ToArray(),
        Decimal(w.PlannedCost), w.Fields.ToDictionary(x => x.Key, x => FieldValueHttp.Write(x.Value)), w.CreatedAt, w.UpdatedAt, w.Archived, State(w.Status),
        w.Overdue, Decimal(w.ActualCost), w.PlanId, w.OccurrenceKey);
}
