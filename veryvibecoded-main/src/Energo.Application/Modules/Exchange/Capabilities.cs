using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;

namespace Energo.Application.Modules.Exchange;

public enum CapabilityCode { FloorPlans, Recognition, Assistant, Forecast, Scenarios, Lua }
public enum CapabilityProvider { Local, Gigachat, Yandexgpt, Qwen, Deepseek }
public sealed record CapabilityStatus(CapabilityCode Code, bool Enabled, bool Available, string? Reason, CapabilityProvider? Provider);

public interface ICapabilityProbe
{
    CapabilityCode Code { get; }
    Task<CapabilityStatus> ReadAsync(CancellationToken cancellationToken);
}

public sealed class Capabilities(ICurrentActor actor, CurrentAccess access, IntegrationTokens integrations,
    IEnumerable<ICapabilityProbe> configured)
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    public async Task<IReadOnlyList<CapabilityStatus>> ListAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated || actor.UserId is not { } id)
            throw new AccessCommandException("unauthenticated", "Authentication required.");

        var allowed = actor.IntegrationTokenId is { } token
            ? await integrations.AuthorizeAsync(token, id, "exchange.read", _ => true, cancellationToken) is not null
            : (await access.GetAsync(cancellationToken))?.Grants.Any(x => x.Permission == "exchange.read") == true;
        if (!allowed) throw new AccessCommandException("permissionDenied", "Exchange read access is required.");

        var probes = configured.ToDictionary(x => x.Code);
        var statuses = new List<CapabilityStatus>();
        foreach (var code in Enum.GetValues<CapabilityCode>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!probes.TryGetValue(code, out var probe))
            {
                statuses.Add(new(code, false, false, "Module is not configured.", null));
                continue;
            }
            try
            {
                using var probeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                CapabilityStatus status;
                try
                {
                    status = await probe.ReadAsync(probeCancellation.Token).WaitAsync(ProbeTimeout, cancellationToken);
                }
                finally
                {
                    // Request cooperative cancellation also when a provider ignores the deadline.
                    // WaitAsync bounds waiting; it does not forcibly terminate provider code.
                    await probeCancellation.CancelAsync();
                }
                if (status.Code != code || status.Available && !status.Enabled
                    || status.Reason is { Length: 0 or > 500 }
                    || status.Provider is { } provider && !Enum.IsDefined(provider))
                    throw new InvalidOperationException("Invalid capability probe result.");
                statuses.Add(status);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // A provider failure must not hide other modules or expose credentials from exceptions.
                // Its enablement is unknown, so advertise it conservatively as disabled/unavailable.
                statuses.Add(new(code, false, false, "Module status is temporarily unavailable.", null));
            }
        }
        return statuses;
    }
}
