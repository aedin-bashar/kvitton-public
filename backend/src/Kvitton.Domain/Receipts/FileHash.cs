using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Kvitton.Domain.Receipts;

public sealed class FileHash : IEquatable<FileHash>
{
    public const int SizeInBytes = 32;

    public const int HexLength = SizeInBytes * 2;

    private readonly byte[] _value;

    private FileHash(byte[] value) => _value = value;

    public static FileHash Compute(ReadOnlySpan<byte> content) => new(SHA256.HashData(content));

    public static FileHash FromBytes(ReadOnlySpan<byte> hash)
    {
        if (hash.Length != SizeInBytes)
        {
            throw new ArgumentException(
                $"A SHA-256 hash is {SizeInBytes} bytes; this one is {hash.Length}.",
                nameof(hash));
        }

        return new FileHash(hash.ToArray());
    }

    public static bool TryParse(string? hex, [NotNullWhen(true)] out FileHash? hash)
    {
        hash = null;

        if (hex is not { Length: HexLength } || !hex.All(char.IsAsciiHexDigit))
        {
            return false;
        }

        hash = new FileHash(Convert.FromHexString(hex));

        return true;
    }

    public static FileHash Parse(string hex) =>
        TryParse(hex, out var hash)
            ? hash
            : throw new ArgumentException(
                $"'{hex}' is not a SHA-256 hash: {HexLength} hexadecimal characters expected.",
                nameof(hex));

    public static bool operator ==(FileHash? left, FileHash? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(FileHash? left, FileHash? right) => !(left == right);

    public byte[] ToArray() => _value.AsSpan().ToArray();

    public string ToHex() => Convert.ToHexStringLower(_value);

    public bool Equals(FileHash? other) =>
        other is not null && _value.AsSpan().SequenceEqual(other._value);

    public override bool Equals(object? obj) => obj is FileHash other && Equals(other);

    public override int GetHashCode() => BitConverter.ToInt32(_value, 0);

    public override string ToString() => ToHex();
}
