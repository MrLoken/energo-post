using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Energo.Application.Modules.Customization;
using Energo.Domain.Modules.Customization;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

internal static partial class FieldValueHttp
{
    internal static IReadOnlyDictionary<Guid, FieldValue> Read(Dictionary<Guid, JsonElement>? fields)
    {
        if (fields is null || fields.Count > 200 || fields.ContainsKey(Guid.Empty)) throw InvalidRequest();
        return fields.ToDictionary(x => x.Key, x => Parse(x.Value));
    }

    internal static decimal ReadDecimal(string? value) => value is { Length: >= 1 and <= 29 } && DecimalPattern().IsMatch(value)
        && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var result) ? result : throw InvalidRequest();

    internal static object Write(CatalogEntryField field) => field.Kind switch
    {
        "text" => new { kind = field.Kind, value = field.Text },
        "number" => new { kind = field.Kind, value = field.Number!.Value.ToString("0.############", CultureInfo.InvariantCulture) },
        "date" => new { kind = field.Kind, value = field.Date },
        "boolean" => new { kind = field.Kind, value = field.Boolean },
        "reference" => new { kind = field.Kind, value = new { entityTypeId = field.TypeId, recordId = field.RecordId } },
        "null" => new { kind = field.Kind },
        _ => throw new InvalidOperationException("Unknown field value kind.")
    };

    private static FieldValue Parse(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.Object || !field.TryGetProperty("kind", out var discriminator)
            || discriminator.ValueKind != JsonValueKind.String)
            throw InvalidRequest();

        var kind = discriminator.GetString();
        var properties = field.EnumerateObject().ToArray();
        if (kind == "null")
            return properties.Length == 1 ? new NullValue() : throw InvalidRequest();

        if (properties.Length != 2 || !field.TryGetProperty("value", out var value))
            throw InvalidRequest();

        return kind switch
        {
            "text" when value.ValueKind == JsonValueKind.String && value.GetString() is { } text
                && text.EnumerateRunes().Count() is >= 1 and <= 10000 => new TextValue(text),
            "number" when value.ValueKind == JsonValueKind.String && value.GetString() is { Length: >= 1 and <= 29 } number
                && DecimalPattern().IsMatch(number) && decimal.TryParse(number, NumberStyles.AllowLeadingSign |
                    NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) => new NumberValue(parsed),
            "date" when value.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => new DateValue(date),
            "boolean" when value.ValueKind is JsonValueKind.True or JsonValueKind.False => new BooleanValue(value.GetBoolean()),
            "reference" => ParseReference(value),
            _ => throw InvalidRequest()
        };
    }

    private static ReferenceValue ParseReference(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 2
            || !value.TryGetProperty("entityTypeId", out var type) || type.ValueKind != JsonValueKind.String
            || !value.TryGetProperty("recordId", out var id) || id.ValueKind != JsonValueKind.String)
            throw InvalidRequest();
        return new(ResourceId(type.GetString()!), ResourceId(id.GetString()!));
    }

    [GeneratedRegex(@"\A-?(0|[1-9][0-9]{0,14})(\.[0-9]{1,12})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalPattern();
}
