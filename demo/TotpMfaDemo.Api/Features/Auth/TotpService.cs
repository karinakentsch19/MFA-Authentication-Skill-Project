using System.Security.Cryptography;
using System.Text;

namespace TotpMfaDemo.Api.Features.Auth;

public sealed class TotpService
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int StepSeconds = 30;

    public string CreateSecret()
    {
        var key = RandomNumberGenerator.GetBytes(20);
        var result = new StringBuilder();
        for (var i = 0; i < key.Length; i += 5)
        {
            ulong block = 0;
            for (var j = 0; j < 5; j++) block = (block << 8) | key[i + j];
            for (var j = 7; j >= 0; j--) result.Append(Alphabet[(int)((block >> (j * 5)) & 31)]);
        }
        return result.ToString();
    }

    public bool TryVerify(string secret, string? code, out long matchedStep)
    {
        matchedStep = -1;
        if (code is null || code.Length != 6 || code.Any(c => c is < '0' or > '9')) return false;
        byte[] key;
        try { key = DecodeBase32(secret); }
        catch (FormatException) { return false; }

        var current = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / StepSeconds;
        for (var step = current - 1; step <= current + 1; step++)
        {
            var candidate = GenerateCode(key, step);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), Encoding.ASCII.GetBytes(code)))
            {
                matchedStep = step;
                return true;
            }
        }
        return false;
    }

    public string ProvisioningUri(string email, string secret)
    {
        const string issuer = "TOTP MFA Demo";
        var label = Uri.EscapeDataString($"{issuer}:{email}");
        return $"otpauth://totp/{label}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period={StepSeconds}";
    }

    private static string GenerateCode(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] DecodeBase32(string value)
    {
        var output = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var raw in value.TrimEnd('=').ToUpperInvariant())
        {
            var index = Alphabet.IndexOf(raw);
            if (index < 0) throw new FormatException();
            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8) { bits -= 8; output.Add((byte)(buffer >> bits)); }
        }
        if (output.Count < 10) throw new FormatException();
        return output.ToArray();
    }
}
