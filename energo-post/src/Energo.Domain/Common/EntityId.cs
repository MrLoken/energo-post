namespace Energo.Domain.Common;

/// <summary>Opaque domain identity. No transport or persistence attributes.</summary>
public sealed record EntityId
{
    public Guid Value { get; }
    public EntityId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("Identity cannot be empty.", nameof(value));
        Value = value;
    }
    public static EntityId New() => new(Guid.NewGuid());
}
