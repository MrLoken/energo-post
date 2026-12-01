namespace Energo.Application.Abstractions;
public interface ICurrentActor
{
    Guid? UserId { get; }
    Guid? IntegrationTokenId => null;
    bool IsAuthenticated { get; }
}
