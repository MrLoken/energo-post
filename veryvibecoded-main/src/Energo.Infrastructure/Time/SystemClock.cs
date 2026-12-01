using Energo.Application.Abstractions;
namespace Energo.Infrastructure.Time;
internal sealed class SystemClock(TimeProvider provider) : IClock { public DateTimeOffset UtcNow => provider.GetUtcNow(); }
