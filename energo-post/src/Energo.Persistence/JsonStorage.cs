using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Energo.Persistence;

internal static class JsonStorage
{
    private static readonly JsonSerializerOptions Options = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 64 };
    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    private static T Deserialize<T>(string value) => JsonSerializer.Deserialize<T>(value, Options)!;
    internal static void Configure<T>(PropertyBuilder<T> property)
    {
        property.HasConversion(value => Serialize(value), json => Deserialize<T>(json)).HasColumnType("jsonb");
        property.Metadata.SetValueComparer(new ValueComparer<T>(
            (a, b) => Serialize(a) == Serialize(b), value => Serialize(value).GetHashCode(StringComparison.Ordinal), value => Deserialize<T>(Serialize(value))));
    }
}
