namespace Energo.Domain.Modules.Customization;
public sealed record CustomRecordMigration(Guid SchemaId, IReadOnlyDictionary<Guid, FieldValue> Values);
