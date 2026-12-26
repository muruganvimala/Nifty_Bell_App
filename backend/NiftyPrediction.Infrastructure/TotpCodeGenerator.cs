using System.Globalization;
using System.Security.Cryptography;

namespace NiftyPrediction.Infrastructure;

public static class TotpCodeGenerator
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Generate(string base32Secret, DateTimeOffset timestamp)
    {
        var key = DecodeBase32(base32Secret);
        var counter = timestamp.ToUnixTimeSeconds() / 30;
        Span<byte> counterBytes = stackalloc byte[sizeof(long)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);

        var hash = HMACSHA1.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0f;
        var binaryCode = ((hash[offset] & 0x7f) << 24)
                         | ((hash[offset + 1] & 0xff) << 16)
                         | ((hash[offset + 2] & 0xff) << 8)
                         | (hash[offset + 3] & 0xff);
        return (binaryCode % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[] DecodeBase32(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("A Base32 TOTP secret is required.", nameof(value));

        var normalized = value.Trim().TrimEnd('=').Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();
        var bytes = new List<byte>(normalized.Length * 5 / 8);
        var buffer = 0;
        var bitsInBuffer = 0;

        foreach (var character in normalized)
        {
            var digit = Base32Alphabet.IndexOf(character);
            if (digit < 0)
                throw new ArgumentException("TOTP secret must use the Base32 alphabet.", nameof(value));

            buffer = (buffer << 5) | digit;
            bitsInBuffer += 5;
            if (bitsInBuffer < 8) continue;

            bitsInBuffer -= 8;
            bytes.Add((byte)(buffer >> bitsInBuffer));
            buffer &= (1 << bitsInBuffer) - 1;
        }

        if (bytes.Count < 10)
            throw new ArgumentException("TOTP secret is too short.", nameof(value));

        return bytes.ToArray();
    }
}
