using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Energo.Application.Modules.Access;

public sealed class DirectoryCursor(byte[] signingKey)
{
    private const int PayloadSize = 72;
    private const int SignatureSize = 32;

    internal sealed record State(long HighWater, DirectoryPosition After, DateTimeOffset ExpiresAt);

    internal string Write(long highWater, DirectoryPosition after, DateTimeOffset expiry, string binding)
    {
        Span<byte> bytes = stackalloc byte[PayloadSize + SignatureSize];
        BinaryPrimitives.WriteInt64BigEndian(bytes, highWater);
        BinaryPrimitives.WriteInt64BigEndian(bytes[8..], after.CreatedAt.UtcTicks);
        after.Id.TryWriteBytes(bytes[16..32]);
        BinaryPrimitives.WriteInt64BigEndian(bytes[32..], expiry.UtcTicks);
        Convert.FromHexString(binding).CopyTo(bytes[40..PayloadSize]);
        HMACSHA256.HashData(signingKey, bytes[..PayloadSize], bytes[PayloadSize..]);
        return Encode(bytes);
    }

    internal State Read(string token, string binding, DateTimeOffset now)
    {
        Span<byte> bytes = stackalloc byte[PayloadSize + SignatureSize];
        if (token.Length != 139 || !Convert.TryFromBase64String(token.Replace('-', '+').Replace('_', '/') + "=",
                bytes, out var count) || count != bytes.Length || token != Encode(bytes))
            throw Invalid();
        Span<byte> expectedSignature = stackalloc byte[SignatureSize];
        HMACSHA256.HashData(signingKey, bytes[..PayloadSize], expectedSignature);
        if (!CryptographicOperations.FixedTimeEquals(bytes[PayloadSize..], expectedSignature)
            || !CryptographicOperations.FixedTimeEquals(bytes[40..PayloadSize], Convert.FromHexString(binding)))
            throw Invalid();

        var expiresAt = new DateTimeOffset(BinaryPrimitives.ReadInt64BigEndian(bytes[32..]), TimeSpan.Zero);
        if (expiresAt <= now) throw new AccessCommandException("cursorExpired", "The cursor has expired.");
        var after = new DirectoryPosition(new DateTimeOffset(BinaryPrimitives.ReadInt64BigEndian(bytes[8..]), TimeSpan.Zero),
            new Guid(bytes[16..32]));
        return new(BinaryPrimitives.ReadInt64BigEndian(bytes), after, expiresAt);
    }

    private static string Encode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static AccessCommandException Invalid() =>
        new("cursorInvalid", "The cursor does not match the current filters or access scope.");
}
