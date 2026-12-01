using Energo.Domain.Common;
using Xunit;
namespace Energo.Domain.Tests;
public sealed class EntityIdTests
{
    [Fact] public void Empty_identity_is_rejected() => Assert.Throws<ArgumentException>(() => new EntityId(Guid.Empty));
    [Fact] public void Generated_identity_is_not_empty() => Assert.NotEqual(Guid.Empty, EntityId.New().Value);
}
