using Energo.Domain.Common;
using Xunit;
namespace Energo.Domain.Tests;

internal static class TestData
{
    public static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly Guid Actor = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid Other = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static ChangeContext Change(AggregateRoot aggregate, Guid? actor = null) => new(actor ?? Actor, T.AddYears(1), aggregate.Version, "Test business reason");
    public static void Error(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainException>(action).Code);
}
