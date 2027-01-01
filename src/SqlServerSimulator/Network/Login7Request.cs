using System.Buffers.Binary;
using System.Text;

namespace SqlServerSimulator.Network;

/// <summary>
/// The fields of a client LOGIN7 message the listener acts on. The session
/// validates <see cref="UserName"/> / <see cref="Password"/> against
/// <see cref="Simulation.Logins"/> once that registry holds a SQL login (Msg 18456
/// on mismatch); until then any credentials are accepted.
/// </summary>
internal sealed class Login7Request
{
    public readonly uint TdsVersion;
    public readonly int PacketSize;
    public readonly string HostName;
    public readonly string UserName;
    public readonly string Password;
    public readonly string AppName;
    public readonly string Database;

    /// <summary>The password the login is to have from now on, where the client asks for one in place of its own (SqlClient's <c>ChangePassword</c>); null otherwise.</summary>
    public string? NewPassword;

    /// <summary>The language the client asked to start in (SqlClient's <c>Current Language</c>), empty for the login's default.</summary>
    public string Language = "";

    /// <summary>
    /// Whether a login whose database can't be opened goes on in its default
    /// one: OptionFlags1's <c>fDatabase</c> left at a warning, as tedious'
    /// <c>fallbackToDefaultDb</c> leaves it where other clients make it fatal.
    /// </summary>
    public bool FallsBackToDefaultDatabase;

    /// <summary>The client's process id, LOGIN7's <c>ClientPID</c>.</summary>
    public readonly int ClientProcessId;

    /// <summary>
    /// The data classification version the client's feature extension asked
    /// for (<c>FEATUREEXT_DATACLASSIFICATION</c>, 0x09), 0 when it asked for none.
    /// </summary>
    public byte DataClassificationVersion;

    /// <summary>Whether the client takes Always Encrypted columns with what it needs to decrypt them (feature 0x04).</summary>
    public bool ColumnEncryption;

    /// <summary>
    /// The JSON support version the client's feature extension asked for
    /// (<c>FEATUREEXT_JSONSUPPORT</c>, 0x0D), 0 when it asked for none.
    /// </summary>
    public byte JsonSupportVersion;

    /// <summary>
    /// The vector support version the client's feature extension asked for
    /// (<c>FEATUREEXT_VECTORSUPPORT</c>, 0x0E), 0 when it asked for none.
    /// </summary>
    public byte VectorSupportVersion;

    /// <summary>
    /// The client's feature extension asked for UTF-8 support
    /// (<c>FEATUREEXT_UTF8_SUPPORT</c>, 0x0A), as every SqlClient does.
    /// </summary>
    public bool Utf8Support;

    /// <summary>
    /// The client's feature extension asked for session recovery
    /// (<c>FEATUREEXT_SRECOVERY</c>, 0x01), as every SqlClient that may retry a
    /// broken connection does.
    /// </summary>
    public bool SessionRecovery;

    /// <summary>The session states to give the new session, each as the FEATUREEXTACK token listed it, empty for a first login.</summary>
    public byte[] RecoveredStates = [];

    /// <summary>The database the broken connection had moved to, empty where it was in the one it logged in to.</summary>
    public string RecoveredDatabase = "";

    /// <summary>The language the broken connection had moved to, empty where it kept its login's.</summary>
    public string RecoveredLanguage = "";

    private Login7Request(uint tdsVersion, int packetSize, int clientProcessId, string hostName, string userName, string password, string appName, string database)
    {
        this.TdsVersion = tdsVersion;
        this.ClientProcessId = clientProcessId;
        this.PacketSize = packetSize;
        this.HostName = hostName;
        this.UserName = userName;
        this.Password = password;
        this.AppName = appName;
        this.Database = database;
    }

    /// <summary>
    /// Parses a LOGIN7 payload. Offsets in the variable section are relative
    /// to the start of the structure, which is the start of the payload.
    /// </summary>
    public static Login7Request Parse(ReadOnlySpan<byte> payload)
    {
        // Fixed part: Length(4) TDSVersion(4) PacketSize(4) ClientProgVer(4)
        // ClientPID(4) ConnectionID(4) OptionFlags1/2, TypeFlags,
        // OptionFlags3 (4×1) ClientTimeZone(4) ClientLCID(4) = 36 bytes,
        // followed by the offset/length pairs.
        if (payload.Length < 36 + (4 * 9))
            throw new InvalidDataException($"LOGIN7 payload is {payload.Length} bytes, shorter than the fixed portion.");

        var tdsVersion = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
        var packetSize = BinaryPrimitives.ReadInt32LittleEndian(payload[8..]);
        var clientProcessId = BinaryPrimitives.ReadInt32LittleEndian(payload[16..]);

        var hostName = ReadField(payload, 36);
        var userName = ReadField(payload, 40);
        var password = ReadPasswordField(payload, 44);
        var appName = ReadField(payload, 48);
        var language = ReadField(payload, 64);
        var database = ReadField(payload, 68);

        var request = new Login7Request(tdsVersion, packetSize, clientProcessId, hostName, userName, password, appName, database) { Language = language, FallsBackToDefaultDatabase = (payload[24] & 0x40) == 0 };
        // OptionFlags3's fChangePassword, whose field only a TDS 7.2 login has room for.
        if ((payload[27] & 0x01) != 0 && payload.Length >= 94)
            request.NewPassword = ReadPasswordField(payload, 86);
        ReadFeatureExtension(payload, request);
        return request;
    }

    /// <summary>
    /// Reads the feature extension block a client flags with OptionFlags3's
    /// fExtension bit: the offset pair at 56 locates a DWORD holding the
    /// block's own offset, and the block is a run of feature id, DWORD
    /// length and data, ended by 0xFF (MS-TDS 2.2.6.4). Session recovery, UTF-8
    /// support and the data classification, JSON and vector support versions
    /// are kept; every other feature goes unacknowledged.
    /// </summary>
    private static void ReadFeatureExtension(ReadOnlySpan<byte> payload, Login7Request request)
    {
        if ((payload[27] & 0x10) == 0)
            return;
        var pointerOffset = BinaryPrimitives.ReadUInt16LittleEndian(payload[56..]);
        if (pointerOffset + 4 > payload.Length)
            throw new InvalidDataException("LOGIN7 feature extension pointer extends past the end of the payload.");
        // The block's offset and each feature's length are DWORDs, read wide
        // so one past int's range is refused rather than wrapping negative.
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(payload[pointerOffset..]);
        if (offset > payload.Length)
            throw new InvalidDataException("LOGIN7 feature extension block lies past the end of the payload.");
        while (offset < payload.Length && payload[(int)offset] != 0xFF)
        {
            if (offset + 5 > payload.Length)
                throw new InvalidDataException("LOGIN7 feature extension entry extends past the end of the payload.");
            var featureId = payload[(int)offset];
            long length = BinaryPrimitives.ReadUInt32LittleEndian(payload[((int)offset + 1)..]);
            if (offset + 5 + length > payload.Length)
                throw new InvalidDataException("LOGIN7 feature extension data extends past the end of the payload.");
            var data = payload.Slice((int)offset + 5, (int)length);
            switch (featureId)
            {
                case SessionStates.FeatureId:
                    request.SessionRecovery = true;
                    if (length != 0)
                        ReadRecovery(data, request);
                    break;
                // Any version but none is answered with 1, the highest a server
                // without an enclave has; none closes the connection, as below.
                case 0x04:
                    request.ColumnEncryption = data is [not 0, ..] ? true : throw new InvalidDataException("LOGIN7 column encryption feature asks for no version.");
                    break;
                // Real closes the connection on a version of none, or of more
                // than its one byte (probed 2026-12-28 against SQL Server 2025).
                case 0x09:
                    request.DataClassificationVersion = data is [not 0]
                        ? data[0]
                        : throw new InvalidDataException("LOGIN7 data classification feature asks for no version.");
                    break;
                case 0x0A:
                    request.Utf8Support = true;
                    break;
                case 0x0D when length >= 1:
                    request.JsonSupportVersion = data[0];
                    break;
                case 0x0E when length >= 1:
                    request.VectorSupportVersion = data[0];
                    break;
            }
            offset += 5 + length;
        }
    }

    /// <summary>
    /// Reads a recovery's two halves, each behind its DWORD length: how the
    /// broken connection logged in and what changed since, both a database, a
    /// collation and a language, then session states.
    /// </summary>
    private static void ReadRecovery(ReadOnlySpan<byte> data, Login7Request request)
    {
        var initial = TakeHalf(ref data);
        _ = TakeText(ref initial);
        _ = Take(ref initial, Take(ref initial, 1)[0]);
        _ = TakeText(ref initial);
        var changed = TakeHalf(ref data);
        request.RecoveredDatabase = TakeText(ref changed);
        _ = Take(ref changed, Take(ref changed, 1)[0]);
        request.RecoveredLanguage = TakeText(ref changed);
        request.RecoveredStates = [.. initial, .. changed];

        static ReadOnlySpan<byte> TakeHalf(ref ReadOnlySpan<byte> from)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(Take(ref from, 4));
            return Take(ref from, length);
        }

        static string TakeText(ref ReadOnlySpan<byte> from) => Encoding.Unicode.GetString(Take(ref from, Take(ref from, 1)[0] * 2));

        static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> from, long length)
        {
            if (length > from.Length)
                throw new InvalidDataException("LOGIN7 session recovery data extends past its end.");
            var taken = from[..(int)length];
            from = from[(int)length..];
            return taken;
        }
    }

    /// <summary>
    /// Reads the password field, undoing the client-side obfuscation MS-TDS
    /// mandates: each byte was nibble-swapped and then XORed with 0xA5, so
    /// decoding XORs first and swaps back before the UCS-2 decode.
    /// </summary>
    private static string ReadPasswordField(ReadOnlySpan<byte> payload, int pairOffset)
    {
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(payload[pairOffset..]);
        var chars = BinaryPrimitives.ReadUInt16LittleEndian(payload[(pairOffset + 2)..]);
        if (chars == 0)
            return "";

        var byteCount = chars * 2;
        if (offset + byteCount > payload.Length)
            throw new InvalidDataException("LOGIN7 variable-section field extends past the end of the payload.");
        var clear = byteCount <= 512 ? stackalloc byte[byteCount] : new byte[byteCount];
        payload.Slice(offset, byteCount).CopyTo(clear);
        for (var i = 0; i < clear.Length; i++)
        {
            var b = (byte)(clear[i] ^ 0xA5);
            clear[i] = (byte)((b >> 4) | (b << 4));
        }
        return Encoding.Unicode.GetString(clear);
    }

    private static string ReadField(ReadOnlySpan<byte> payload, int pairOffset)
    {
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(payload[pairOffset..]);
        var chars = BinaryPrimitives.ReadUInt16LittleEndian(payload[(pairOffset + 2)..]);
        if (chars == 0)
            return "";

        var byteCount = chars * 2;
        return offset + byteCount > payload.Length
            ? throw new InvalidDataException("LOGIN7 variable-section field extends past the end of the payload.")
            : Encoding.Unicode.GetString(payload.Slice(offset, byteCount));
    }
}
