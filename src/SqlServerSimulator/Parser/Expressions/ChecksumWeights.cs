using System.Numerics;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// What <c>CHECKSUM</c> folds for a string: the letters of its sort key
/// (<see cref="Collation.WindowsCollation.SortKeyUnits"/>), so case and accents
/// fold away whatever the name's sensitivity (<c>N'aB'</c>, <c>N'ab'</c> and
/// <c>N'a-b '</c> hash alike, and so do <c>N'é'</c> and <c>N'e'</c>). The bytes
/// fold four at a time as little-endian words while four remain, then one at
/// a time, each step <c>h = rotl(h, 3) ^ unit</c> from zero (probed 2026-10-06
/// against SQL Server 2025).
/// </summary>
internal static class ChecksumWeights
{
    /// <summary>Folds <paramref name="text"/> as <paramref name="collation"/> weighs it.</summary>
    internal static uint Fold(Collation.WindowsCollation collation, string text)
    {
        // A ligature is up to three letters, which are most often two units.
        const int UnitsPerCharacter = 6;
        var units = text.Length <= 64 ? stackalloc ushort[text.Length * UnitsPerCharacter] : new ushort[text.Length * UnitsPerCharacter];
        var length = collation.SortKeyUnits(text, units) * 2;
        var hash = 0u;
        var position = 0;
        for (; length - position >= 4; position += 4)
            hash = BitOperations.RotateLeft(hash, 3) ^ (ByteAt(units, position) | (ByteAt(units, position + 1) << 8) | (ByteAt(units, position + 2) << 16) | (ByteAt(units, position + 3) << 24));
        for (; position < length; position++)
            hash = BitOperations.RotateLeft(hash, 3) ^ ByteAt(units, position);
        return hash;

        static uint ByteAt(ReadOnlySpan<ushort> units, int index) =>
            (index & 1) == 0 ? (uint)(units[index >> 1] >> 8) : (uint)(units[index >> 1] & 0xFF);
    }
}
