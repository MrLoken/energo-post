using Energo.Domain.Common;
using Energo.Domain.Modules.Maintenance;
using Xunit;

namespace Energo.Domain.Tests;

public sealed class WorkOrderContractTests
{
    private static ChangeContext Context(WorkOrder work) => new(Guid.NewGuid(), DateTimeOffset.UtcNow, work.Version, "Synthetic change");
    private static WorkOrder Work() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Repair", null,
        DateTimeOffset.UtcNow.AddDays(1), [new(Guid.NewGuid(), "Required", true, false)],
        description: "Replace the fixture", scheduledAt: DateTimeOffset.UtcNow);
    [Fact] public void Unassigned_work_roundtrips_description_schedule_and_assignment()
    {
        var work = Work(); var restored = WorkOrder.Restore(work.CaptureState());
        Assert.Null(restored.AssigneeId); Assert.Equal(work.Description, restored.Description); Assert.Equal(work.ScheduledAt, restored.ScheduledAt);
        var contractor = Guid.NewGuid(); restored.Assign(null, contractor, Context(restored)); Assert.Equal(contractor, restored.ContractorId);
    }
    [Fact] public void Invalid_submission_does_not_change_checklist_cost_or_version()
    {
        var work = Work(); work.Start(Context(work)); var version = work.Version;
        Assert.Throws<DomainException>(() => work.Submit(new Dictionary<Guid, bool> { [work.Checklist[0].Id] = false }, 10m, [], Context(work)));
        Assert.Equal(version, work.Version); Assert.Null(work.ActualCost); Assert.False(work.Checklist[0].Completed);
        work.Submit(new Dictionary<Guid, bool> { [work.Checklist[0].Id] = true }, 10m, [], Context(work));
        Assert.Equal(version + 1, work.Version); Assert.Equal(WorkState.AwaitingAcceptance, work.State);
    }
    [Fact] public void Schedule_validation_and_terminal_only_archive_preserve_state()
    {
        var work = Work(); var before = work.DueAt;
        Assert.Throws<DomainException>(() => work.Reschedule(before.AddDays(1), before, Context(work)));
        Assert.Equal(before, work.DueAt); Assert.Throws<DomainException>(() => work.Retire(Context(work)));
        work.Cancel(Context(work)); work.Retire(Context(work)); Assert.True(work.Archived);
    }
}
