using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Exchange;
using Energo.Domain.Modules.Access;
using Xunit;

namespace Energo.Api.Tests;

public sealed class CapabilityTests
{
    private sealed class Actor : ICurrentActor
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public bool IsAuthenticated => true;
    }
    private sealed class Access(Actor actor, bool permitted) : ICurrentAccessReader
    {
        public Task<SessionUser?> FindUserAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<SessionUser?>(new(id, "1", "Synthetic", "test@example.invalid", "stamp"));
        public Task<IReadOnlyList<RoleAssignment>> ListAssignmentsAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RoleAssignment>>(permitted
                ? [new RoleAssignment(Guid.NewGuid(), actor.UserId!.Value, Role.Employee, AccessScope.Network())] : []);
    }
    private sealed class Probe(CapabilityCode code, Func<CancellationToken, Task<CapabilityStatus>> read) : ICapabilityProbe
    {
        public CapabilityCode Code => code;
        public Task<CapabilityStatus> ReadAsync(CancellationToken ct) => read(ct);
    }
    private static Capabilities Service(bool permitted, params ICapabilityProbe[] probes)
    {
        var actor = new Actor();
        // Human-user path never invokes integration token authorization.
        return new(actor, new(actor, new Access(actor, permitted)), null!, probes);
    }
    [Fact]
    public async Task Failed_provider_does_not_hide_healthy_modules_or_leak_exception_text()
    {
        var service = Service(true,
            new Probe(CapabilityCode.Assistant, _ => throw new InvalidOperationException("secret-provider-credential")),
            new Probe(CapabilityCode.Forecast, _ => Task.FromResult(new CapabilityStatus(CapabilityCode.Forecast, true, true, null, CapabilityProvider.Local))));
        var statuses = await service.ListAsync(default);
        Assert.Equal(Enum.GetValues<CapabilityCode>().Length, statuses.Count);
        var failed = Assert.Single(statuses, x => x.Code == CapabilityCode.Assistant);
        Assert.False(failed.Available); Assert.False(failed.Enabled); Assert.Null(failed.Provider);
        Assert.DoesNotContain("secret", failed.Reason!);
        Assert.True(Assert.Single(statuses, x => x.Code == CapabilityCode.Forecast).Available);
    }
    [Fact]
    public async Task Caller_cancellation_is_propagated()
    {
        using var cancellation = new CancellationTokenSource();
        var service = Service(true, new Probe(CapabilityCode.Assistant, ct =>
        {
            cancellation.Cancel(); ct.ThrowIfCancellationRequested(); throw new InvalidOperationException();
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ListAsync(cancellation.Token));
    }
    [Fact]
    public async Task Invalid_probe_result_is_not_published()
    {
        var service = Service(true, new Probe(CapabilityCode.Lua, _ =>
            Task.FromResult(new CapabilityStatus(CapabilityCode.Assistant, true, true, null, null))));
        Assert.False(Assert.Single(await service.ListAsync(default), x => x.Code == CapabilityCode.Lua).Available);
    }
    [Fact]
    public async Task Authorization_runs_before_provider_probes()
    {
        var invoked = false;
        var service = Service(false, new Probe(CapabilityCode.Lua, _ => { invoked = true; throw new InvalidOperationException(); }));
        var error = await Assert.ThrowsAsync<AccessCommandException>(() => service.ListAsync(default));
        Assert.Equal("permissionDenied", error.Code); Assert.False(invoked);
    }

    [Fact]
    public async Task Hung_async_probe_is_cancelled_and_does_not_prevent_other_statuses()
    {
        var pending = new TaskCompletionSource<CapabilityStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken probeToken = default;
        var service = Service(true,
            new Probe(CapabilityCode.Assistant, ct => { probeToken = ct; return pending.Task; }),
            new Probe(CapabilityCode.Forecast, _ => Task.FromResult(new CapabilityStatus(CapabilityCode.Forecast, true, true, null, CapabilityProvider.Local))));
        try
        {
            var statuses = await service.ListAsync(default).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(probeToken.IsCancellationRequested);
            Assert.False(Assert.Single(statuses, x => x.Code == CapabilityCode.Assistant).Available);
            Assert.True(Assert.Single(statuses, x => x.Code == CapabilityCode.Forecast).Available);
        }
        finally { pending.TrySetCanceled(); }
    }

    [Fact]
    public async Task Client_cancellation_interrupts_even_a_probe_ignoring_its_token()
    {
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource<CapabilityStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = Service(true, new Probe(CapabilityCode.Assistant, _ =>
        {
            cancellation.Cancel(); return pending.Task;
        }));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ListAsync(cancellation.Token));
        }
        finally { pending.TrySetCanceled(); }
    }
}
