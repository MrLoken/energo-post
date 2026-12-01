using Energo.Domain.Common;

namespace Energo.Domain.Modules.Customization;

public enum CatalogKind { ObjectTypes, EquipmentTypes, WorkTypes, Resources, Custom }

public sealed class CatalogDefinition : AggregateRoot
{
    public string Code { get; }
    public string Name { get; private set; }
    public CatalogKind Kind { get; }

    public CatalogDefinition(Guid id, string code, string name, CatalogKind kind)
        : this(id, 1, false, code, name, kind) { }

    private CatalogDefinition(Guid id, long version, bool archived, string code, string name, CatalogKind kind)
        : base(id, version, archived)
    {
        Code = Rules.Text(code, 80);
        Name = Rules.Text(name);
        Kind = Rules.EnumValue(kind);
    }

    public static CatalogDefinition Restore(Guid id, long version, bool archived, string code, string name, CatalogKind kind) =>
        new(id, version, archived, code, name, kind);

    public void Rename(string name, ChangeContext context)
    {
        EnsureChange(context);
        Name = Rules.Text(name);
        Changed("catalogRenamed", context);
    }

    public void AddEntry(ChangeContext context)
    {
        EnsureChange(context);
        Changed("catalogEntryAdded", context);
    }

    public void Retire(ChangeContext context, bool hasActiveEntries)
    {
        EnsureChange(context);
        Rules.Require(!hasActiveEntries, "catalogInUse", "Archive active catalog entries first.");
        Archive(context);
    }
}
