using System.Security.Cryptography;

namespace SqlServerSimulator.Network;

/// <summary>
/// The options of a client's PRELOGIN message, and the answer to them. As by a
/// real server (probed 2027-01-01 against SQL Server 2025), only the options a
/// client sent are answered, in the order of their tokens: Elixir's driver
/// takes an unasked-for INSTOPT for the encryption granted.
/// </summary>
internal sealed class Prelogin
{
    private readonly byte[]?[] options = new byte[]?[Tds.PreloginNonce + 1];

    private Prelogin()
    {
    }

    /// <summary>The encryption the client asks for, null where it says nothing of it.</summary>
    public byte? Encryption => this.options[Tds.PreloginEncryption]?[0];

    public bool Mars => this.options[Tds.PreloginMars] is [1];

    public bool FedAuthRequired => this.options[Tds.PreloginFedAuthRequired] is not null;

    /// <summary>
    /// The ids the client names its connection and its activity by; the
    /// activity's sequence after them real's events leave at 0 (captured
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    public (Guid Connection, Guid Activity)? TraceIds => this.options[Tds.PreloginTraceId] is { } ids ? (new(ids.AsSpan(0, 16)), new(ids.AsSpan(16, 16))) : null;

    /// <summary>Reads a PRELOGIN's options, or null for one real hangs up on: VERSION opens it, and each option it knows comes once and in its exact form.</summary>
    public static Prelogin? Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty || payload[0] != Tds.PreloginVersion)
            return null;

        var parsed = new Prelogin();
        for (var i = 0; ; i += 5)
        {
            if (i >= payload.Length)
                return null;
            var token = payload[i];
            if (token == Tds.PreloginTerminator)
                return parsed;
            if (i + 5 > payload.Length)
                return null;

            var offset = (payload[i + 1] << 8) | payload[i + 2];
            var length = (payload[i + 3] << 8) | payload[i + 4];
            if (offset + length > payload.Length)
                return null;
            if (token >= parsed.options.Length)
                continue;

            var value = payload.Slice(offset, length);
            var wellFormed = token switch
            {
                Tds.PreloginVersion => length == 6,
                Tds.PreloginEncryption => length == 1,
                Tds.PreloginInstance => length != 0 && value[^1] == 0 && value.TrimEnd((byte)0).IndexOf((byte)0) < 0,
                Tds.PreloginThreadId => length == 4,
                Tds.PreloginMars => value is [0 or 1],
                Tds.PreloginTraceId => length == 36,
                Tds.PreloginFedAuthRequired => value is [1],
                _ => length == 32,
            };
            if (!wellFormed || parsed.options[token] is not null)
                return null;
            parsed.options[token] = value.ToArray();
        }
    }

    /// <summary>Builds the answer, which grants <paramref name="encryption"/> to a client that asked about it.</summary>
    public byte[] Respond(byte encryption)
    {
        var data = new List<(byte Token, byte[] Value)>();
        for (byte token = 0; token < this.options.Length; token++)
        {
            if (this.options[token] is not { } asked)
                continue;
            data.Add((token, token switch
            {
                // Major, minor, build (big-endian) and a zero sub-build.
                Tds.PreloginVersion =>
                [
                    checked((byte)ReferenceBuild.Version.Major),
                    checked((byte)ReferenceBuild.Version.Minor),
                    (byte)(ReferenceBuild.Version.Build >> 8),
                    (byte)(ReferenceBuild.Version.Build & 0xFF),
                    0,
                    0,
                ],
                Tds.PreloginEncryption => [encryption],
                Tds.PreloginInstance => [NamesThisInstance(asked) ? (byte)0 : (byte)1],
                Tds.PreloginMars => asked,
                Tds.PreloginFedAuthRequired => [0],
                Tds.PreloginNonce => RandomNumberGenerator.GetBytes(32),
                _ => [],
            }));
        }

        // A five-byte descriptor each, the terminator, then the values the
        // descriptors' offsets point at.
        var response = new List<byte>();
        var offset = (data.Count * 5) + 1;
        foreach (var (token, value) in data)
        {
            response.AddRange([token, (byte)(offset >> 8), (byte)offset, (byte)(value.Length >> 8), (byte)value.Length]);
            offset += value.Length;
        }
        response.Add(Tds.PreloginTerminator);
        foreach (var (_, value) in data)
            response.AddRange(value);
        return [.. response];
    }

    /// <summary>Whether an INSTOPT names no instance or the default one.</summary>
    private static bool NamesThisInstance(ReadOnlySpan<byte> asked)
    {
        var name = asked.TrimEnd((byte)0);
        return name.IsEmpty || System.Text.Ascii.EqualsIgnoreCase(name, "MSSQLServer"u8);
    }
}
