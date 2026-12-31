namespace SqlServerSimulator.Parser;

/// <summary>
/// Which characters an unquoted name is made of, real's rule being Unicode
/// 3.2's: it starts with a letter or a letter number (<c>Ⅷ</c>) or <c>_</c>
/// (<c>＿</c> too), and goes on with those, combining marks, the spacing ones
/// of the Indic scripts included, digits, connectors (<c>・</c>), format
/// characters, <c>@</c>, <c>#</c> and <c>$</c>. A letter Unicode got later is
/// none, nor is any past the basic plane (every character of it probed
/// 2026-12-31 against SQL Server 2025).
/// </summary>
internal static class IdentifierCharacters
{
    /// <summary>
    /// The classes of the characters from U+0080 on as runs, a count in
    /// hexadecimal where it is above one and then <c>S</c> for one that may
    /// start a name, <c>P</c> for one that may only be a later part of it and
    /// <c>-</c> for any other: Unicode 3.2's categories L*, Nl and U+FF3F, then
    /// Mn, Mc, Nd, Pc and Cf. .NET's own are a later Unicode's, and change with
    /// the runtime.
    /// </summary>
    private const string Runs =
        "2a-Sa-S4-S5-17S-1fS-129S-12S1c-5eS2-9S2-7Se-2Se-5S9-S11-50P10-10Pa-Sb-S-3S-S-14S-2cS-26Sa-82S-4P3-45S-26S2-2S6"
        + "-10S21-26S2-S7-27S9-11P-17P-3P-P-2P-Pb-1bS5-3S2e-1aS5-bSbPa-aP4-2SP63S-S8P-6P2S2P-4P2-aP3S12-PSP1bS3-1bP35-26S"
        + "bPS14f-3P-35S2-PS10P2-S4P3-aS2P2-aP11-3P-8S2-2S2-16S-7S-S3-4S2-P-7P2-2P2-3P9-P4-2S-3S2P2-aP2S10-P2-6S4-2S2-16S"
        + "-7S-2S-2S-2S2-P-5P4-2P2-3Pb-4S-S7-cP3Sc-3P-7S-S-3S-16S-7S-2S-5S2-PS8P-3P-3P2-Sf-S5-aP11-3P-8S2-2S2-16S-7S-2S2-"
        + "4S2-PS6P3-2P2-3P8-2P4-2S-3S4-aP12-PS-6S3-3S-4S3-2S-S-2S3-2S3-3S3-8S-3S4-5P3-3P-4P9-Pf-9P11-3P-8S-3S-17S-aS-5S4"
        + "-7P-3P-4P7-2P9-2S4-aP12-2P-8S-3S-17S-aS-5S4-7P-3P-4P7-2P7-S-2S4-aP12-2P-8S-3S-17S-10S4-6P2-3P-4P9-P8-2S4-aP12-"
        + "2P-12S3-18S-9S-S2-7S3-P4-6P-P-8P12-2Pd-30SP2S7P5-7S8P-aP27-2S-S2-2S-S2-S6-4S-7S-3S-S-S2-2S-4SP2S6P-2PS2-5S-S-6"
        + "P2-aP2-2S22-S17-2P6-aPb-P-P-P4-2P8S-22S6-14P-2P4S4-8P-24P9-P39-22S-5S-2S-7P3-4P6-aP6-6S4P46-26Sa-29S7-5aS5-44S"
        + "5-52S6-7S-3fS-S-4S2-7S-S-4S2-27S-S-4S2-1fS-S-4S2-7S-S-4S2-7S-7S-17S-1fS-S-4S2-7S-27S-13Se-9P2e-55Sc-26cS2-8Sa-"
        + "1aS5-4bS3-3Sf-dS-4S3Pb-12S3Pb-12S2Pc-dS-3S-2Pc-34S20P3-S4-S3-aP21-4P-aP6-58S8-29SP556-9cS4-5aS6-16S2-6S2-26S2-"
        + "6S2-8S-S-S-S-1fS2-35S-7S-S3-3S-7S3-4S2-6S4-dS5-3S-7Sf-4P1a-5P10-2P1f-4P6-6P-Sd-S50-dP4-P3-6P17-S4-S2-aS-S3-5S6"
        + "-S-S-S-4S-3S-7S3-3S5-5S16-24Se81-3S19-9S6P-5S2-5S4-56S2-2P2-3S-5aSP4S5-28S4-5eS11-18S38-10S200-19b6S4a-51a6S5a"
        + "-48dS773-2ba4S215c-12eS2-3bS95-7Sc-5S5-SPaS-dS-5S-S-2S-2S-6cS21-16bS12-40S2-36S28-cS4-10P10-4Pf-2P18-3P20-5S-8"
        + "7S2-P10-aP7-1aS4-S-1aSa-P59S3-6S2-6S2-6S2-3S1c-3P4-";

    private static readonly (ulong[] Starts, ulong[] Continues) table = Load();

    /// <summary>Whether <paramref name="c"/> can start an unquoted name; <c>@</c> and <c>#</c>, which start a variable's and a temporary object's, are not asked about.</summary>
    public static bool Starts(char c) => c < 0x80
        ? c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_'
        : ((table.Starts[c >> 6] >> (c & 63)) & 1) != 0;

    /// <summary>Whether <paramref name="c"/> can follow the first character of an unquoted name.</summary>
    public static bool Continues(char c) => c < 0x80
        ? c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '@' or '#' or '$'
        : ((table.Continues[c >> 6] >> (c & 63)) & 1) != 0;

    private static (ulong[] Starts, ulong[] Continues) Load()
    {
        var starts = new ulong[1024];
        var continues = new ulong[1024];
        var at = 0x80;
        var count = 0;
        foreach (var c in Runs)
        {
            if (char.IsAsciiHexDigitLower(c))
            {
                count = (count * 16) + Convert.ToInt32(c.ToString(), 16);
                continue;
            }
            for (var end = at + Math.Max(count, 1); at < end; at++)
            {
                if (c is 'S')
                    starts[at >> 6] |= 1UL << (at & 63);
                if (c is 'S' or 'P')
                    continues[at >> 6] |= 1UL << (at & 63);
            }
            count = 0;
        }
        return (starts, continues);
    }
}
