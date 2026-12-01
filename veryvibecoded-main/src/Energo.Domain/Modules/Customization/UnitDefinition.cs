using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;

namespace Energo.Domain.Modules.Customization;

public sealed class UnitDefinition : AggregateRoot
{
    public Unit Conversion { get; }
    public string Code => Conversion.Symbol;
    public string Name { get; }

    public UnitDefinition(Guid id, string code, string name, Dimension dimension, decimal factor)
        : this(id, 1, false, code, name, dimension, factor) { }

    private UnitDefinition(Guid id, long version, bool archived, string code, string name, Dimension dimension, decimal factor)
        : base(id, version, archived)
    {
        Conversion = new Unit(id, code, dimension, factor);
        Name = Rules.Text(name);
    }

    public static UnitDefinition Restore(Guid id, long version, bool archived, string code, string name, Dimension dimension, decimal factor) =>
        new(id, version, archived, code, name, dimension, factor);

    public void Retire(ChangeContext context, bool isInUse)
    {
        EnsureChange(context);
        Rules.Require(!isInUse, "unitInUse", "An active definition still uses this unit.");
        Archive(context);
    }
}
