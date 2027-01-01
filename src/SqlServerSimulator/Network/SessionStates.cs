using System.Buffers.Binary;
using System.Data;
using System.Globalization;
using System.Runtime.InteropServices;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Network;

/// <summary>
/// The session states a client that asked for session recovery is kept told
/// of, so that it can open the session again where its connection broke: what
/// each <c>SET</c> option holds, sent as it changes at the end of a response,
/// and whether the session holds something a new one couldn't be given. The
/// client hands them back as it logs in again and reads none of them, so their
/// ids, lengths and bits are real's as far as they show (captured 2026-12-28
/// against SQL Server 2025 one option at a time).
/// </summary>
internal sealed class SessionStates
{
    /// <summary>LOGIN7's and the FEATUREEXTACK token's id for session recovery.</summary>
    public const byte FeatureId = 0x01;

    /// <summary>The state that is no option's: why the session can't be recovered, 0 where it can.</summary>
    private const byte Unrecoverable = 254;

    private const byte Options = 0, DateSettings = 2, DeadlockPriority = 4, LockTimeout = 5, Statistics = 6, Isolation = 7, RowCount = 8, TextSize = 9, IdentityInsert = 10, ContextInfo = 11;

    /// <summary>The states an acknowledged login lists, those of a value it always has.</summary>
    private static readonly byte[] acknowledged = [Options, DateSettings, DeadlockPriority, LockTimeout, Statistics, Isolation, RowCount, TextSize];

    private static readonly byte[] all = [.. acknowledged, IdentityInsert, ContextInfo];

    /// <summary>What the client was last told of each state, by id, null for one never sent.</summary>
    private readonly byte[]?[] told = new byte[]?[ContextInfo + 1];

    private byte toldReason;
    private uint sequence;

    /// <summary>
    /// The states of a session just logged in, in the FEATUREEXTACK token's
    /// form; the client takes them as what a reset puts the session back to.
    /// </summary>
    public byte[] Acknowledge(SimulatedDbConnection connection)
    {
        this.Settle(connection);
        var data = new List<byte>();
        foreach (var id in all)
        {
            if (this.told[id] is { } value && (value.Length != 0 || acknowledged.Contains(id)))
                Append(data, id, value);
        }
        return [.. data];
    }

    /// <summary>Takes the client as knowing how <paramref name="connection"/> stands, as after a login or a pooled connection's reset.</summary>
    public void Settle(SimulatedDbConnection connection)
    {
        Span<byte> buffer = stackalloc byte[OptionsBase.Length];
        foreach (var id in all)
            this.told[id] = Read(connection, id, buffer).ToArray();
        this.toldReason = 0;
    }

    /// <summary>
    /// The SESSIONSTATE token's data for what changed since the client was last
    /// told, or null for nothing. A session that can't be recovered says only
    /// that, and its options once it can again.
    /// </summary>
    public byte[]? Changes(SimulatedDbConnection connection)
    {
        var reason = UnrecoverableReason(connection);
        List<byte>? data = null;
        if (reason == 0)
        {
            Span<byte> buffer = stackalloc byte[OptionsBase.Length];
            foreach (var id in all)
            {
                var value = Read(connection, id, buffer);
                if (!value.SequenceEqual(this.told[id]))
                    Append(data ??= [], id, this.told[id] = value.ToArray());
            }
        }
        if (reason != this.toldReason)
        {
            this.toldReason = reason;
            Append(data ??= [], Unrecoverable, [reason, 0, 0, 0]);
        }
        if (data is null)
            return null;

        var token = new byte[5 + data.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(token, ++this.sequence);
        token[4] = reason == 0 ? (byte)1 : (byte)0;
        data.CopyTo(token, 5);
        return token;
    }

    /// <summary>
    /// What <paramref name="connection"/> holds that a new session couldn't be
    /// given, by real's numbers: an open transaction, a temporary object, a
    /// trace flag ever switched, a global or API cursor, an XML document ever
    /// prepared, a session's application lock, an impersonation. The least of
    /// them answers for the others, and 0 for none.
    /// </summary>
    internal static byte UnrecoverableReason(SimulatedDbConnection connection) =>
        connection.CurrentTransaction is not null ? (byte)4
        : connection.OwnsTemporaryObjects ? (byte)5
        : connection.SwitchedTraceFlag ? (byte)6
        : connection.ApiCursors.Count != 0 || !connection.Cursors.IsEmptyLockFree() ? (byte)7
        : connection.PreparedAnXmlDocument ? (byte)10
        : connection.SessionAppLocks.Count != 0 ? (byte)12
        : connection.Security.IsImpersonating ? (byte)13
        : (byte)0;

    /// <summary>Every state of <paramref name="connection"/>, as <see cref="Recover"/> takes them.</summary>
    public static byte[] Capture(SimulatedDbConnection connection)
    {
        Span<byte> buffer = stackalloc byte[OptionsBase.Length];
        var data = new List<byte>();
        foreach (var id in all)
            Append(data, id, Read(connection, id, buffer));
        return [.. data];
    }

    /// <summary>Puts <paramref name="connection"/>'s options as the client last knew them, from the states it hands back.</summary>
    /// <exception cref="InvalidDataException">A state no server sent, at which real drops the client.</exception>
    public static void Recover(SimulatedDbConnection connection, ReadOnlySpan<byte> states)
    {
        while (TryTake(ref states, out var id, out var value))
            Write(connection, id, value);
    }

    private static void Append(List<byte> data, byte id, ReadOnlySpan<byte> value)
    {
        data.Add(id);
        if (value.Length < 0xFF)
        {
            data.Add((byte)value.Length);
        }
        else
        {
            data.Add(0xFF);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, value.Length);
            data.AddRange(length);
        }
        data.AddRange(value);
    }

    private static bool TryTake(ref ReadOnlySpan<byte> states, out byte id, out ReadOnlySpan<byte> value)
    {
        id = 0;
        value = default;
        if (states.IsEmpty)
            return false;
        if (states.Length < 2)
            throw Malformed();
        id = states[0];
        long length = states[1];
        states = states[2..];
        if (length == 0xFF)
        {
            if (states.Length < 4)
                throw Malformed();
            length = BinaryPrimitives.ReadUInt32LittleEndian(states);
            states = states[4..];
        }
        if (length > states.Length)
            throw Malformed();
        value = states[..(int)length];
        states = states[(int)length..];
        return true;
    }

    private static InvalidDataException Malformed() => new("The client handed back session states no server sent.");

    /// <summary>Writes the state's value into <paramref name="buffer"/> and returns it, or an array of its own for one that may be longer.</summary>
    private static ReadOnlySpan<byte> Read(SimulatedDbConnection connection, byte id, Span<byte> buffer)
    {
        switch (id)
        {
            case Options:
                ReadOptions(connection, buffer);
                return buffer[..OptionsBase.Length];
            case DateSettings:
                buffer[0] = connection.DateFirst;
                buffer[1] = (byte)(Array.IndexOf(dateOrders, connection.DateFormat) + 1);
                return buffer[..2];
            case DeadlockPriority:
                buffer[0] = unchecked((byte)(sbyte)connection.DeadlockPriority);
                return buffer[..1];
            case Statistics:
                buffer[0] = (byte)((connection.StatisticsTime ? 1 : 0) | (connection.StatisticsIo ? 2 : 0));
                return buffer[..1];
            case Isolation:
                buffer[0] = connection.SessionIsolationLevel switch
                {
                    IsolationLevel.ReadUncommitted => 1,
                    IsolationLevel.RepeatableRead => 3,
                    IsolationLevel.Serializable => 4,
                    IsolationLevel.Snapshot => 5,
                    _ => 2,
                };
                return buffer[..1];
            case RowCount:
                BinaryPrimitives.WriteInt64LittleEndian(buffer, connection.RowCountLimit);
                return buffer[..8];
            case IdentityInsert:
                return connection.IdentityInsertHolder is { OwningDatabase: { } owner } table
                    ? MemoryMarshal.AsBytes(string.Concat(owner.Name, "\0", table.ObjectId.ToString(CultureInfo.InvariantCulture)).AsSpan())
                    : [];
            case ContextInfo:
                return connection.ContextInfo;
            default:
                BinaryPrimitives.WriteInt32LittleEndian(buffer, id == LockTimeout ? connection.LockTimeoutMillis : connection.TextSize);
                return buffer[..4];
        }
    }

    private static HeapTable? TableOf(Database database, int objectId)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                if (table.ObjectId == objectId)
                    return table;
            }
        }
        return null;
    }

    private static void Write(SimulatedDbConnection connection, byte id, ReadOnlySpan<byte> value)
    {
        switch (id, value.Length)
        {
            case (Options, 9):
                WriteOptions(connection, value);
                break;
            case (DateSettings, 2) when value[0] is >= 1 and <= 7 && value[1] >= 1 && value[1] <= dateOrders.Length:
                connection.DateFirst = value[0];
                connection.DateFormat = dateOrders[value[1] - 1];
                break;
            case (DeadlockPriority, 1):
                connection.DeadlockPriority = unchecked((sbyte)value[0]);
                break;
            case (LockTimeout, 4):
                connection.LockTimeoutMillis = BinaryPrimitives.ReadInt32LittleEndian(value);
                break;
            case (Statistics, 1):
                connection.StatisticsTime = (value[0] & 1) != 0;
                connection.StatisticsIo = (value[0] & 2) != 0;
                break;
            case (Isolation, 1) when value[0] is >= 1 and <= 5:
                connection.SessionIsolationLevel = value[0] switch
                {
                    1 => IsolationLevel.ReadUncommitted,
                    3 => IsolationLevel.RepeatableRead,
                    4 => IsolationLevel.Serializable,
                    5 => IsolationLevel.Snapshot,
                    _ => IsolationLevel.ReadCommitted,
                };
                break;
            case (RowCount, 8):
                connection.RowCountLimit = BinaryPrimitives.ReadInt64LittleEndian(value);
                break;
            case (TextSize, 4):
                connection.TextSize = BinaryPrimitives.ReadInt32LittleEndian(value);
                break;
            case (IdentityInsert, _):
                var names = new string(MemoryMarshal.Cast<byte, char>(value)).Split('\0');
                connection.IdentityInsertTable = names.Length == 2 && connection.Simulation.Databases.TryGetValue(names[0], out var owner)
                    && int.TryParse(names[1], CultureInfo.InvariantCulture, out var objectId)
                    ? TableOf(owner, objectId)
                    : null;
                break;
            case (ContextInfo, <= 128):
                connection.ContextInfo = value.IsEmpty ? null : value.ToArray();
                break;
            // The client keeps it with the rest, and logs in again only while it says nothing.
            case (Unrecoverable, 4) when !value.ContainsAnyExcept((byte)0):
                break;
            default:
                throw Malformed();
        }
    }

    private static readonly DateOrder[] dateOrders = [DateOrder.Mdy, DateOrder.Dmy, DateOrder.Ymd, DateOrder.Ydm, DateOrder.Myd, DateOrder.Dym];

    // The bytes a new session's options have besides their bits.
    private static ReadOnlySpan<byte> OptionsBase => [0x00, 0x00, 0x00, 0x00, 0xFF, 0xE7, 0xFF, 0xFF, 0x00];

    /// <summary>Each option's byte and bit among the nine.</summary>
    private static readonly (int Byte, byte Bit, Func<SimulatedDbConnection, bool> Get, Action<SimulatedDbConnection, bool> Set)[] options =
    [
        (0, 0x02, static c => c.ArithIgnore, static (c, on) => c.ArithIgnore = on),
        (0, 0x04, static c => c.NoCount, static (c, on) => c.NoCount = on),
        (0, 0x10, static c => c.XactAbort, static (c, on) => c.XactAbort = on),
        (0, 0x20, static c => c.NoBrowseTable, static (c, on) => c.NoBrowseTable = on),
        (0, 0x40, static c => c.NoExec, static (c, on) => c.NoExec = on),
        (1, 0x08, static c => c.NumericRoundabort, static (c, on) => c.NumericRoundabort = on),
        (1, 0x10, static c => c.Arithabort, static (c, on) => c.Arithabort = on),
        (1, 0x20, static c => c.AnsiPadding, static (c, on) => c.AnsiPadding = on),
        (1, 0x40, static c => !c.AnsiNullDefaultOff, static (c, on) => c.AnsiNullDefaultOn = on),
        (2, 0x01, static c => c.ConcatNullYieldsNull, static (c, on) => c.ConcatNullYieldsNull = on),
        (2, 0x04, static c => c.ParseOnly, static (c, on) => c.ParseOnly = on),
        (2, 0x20, static c => c.FmtOnly, static (c, on) => c.FmtOnly = on),
        (2, 0x80, static c => c.QuotedIdentifiers, static (c, on) => c.QuotedIdentifiers = on),
        (3, 0x02, static c => c.CursorCloseOnCommit, static (c, on) => c.CursorCloseOnCommit = on),
        (3, 0x04, static c => c.AnsiNulls, static (c, on) => c.AnsiNulls = on),
        (3, 0x10, static c => c.AnsiWarnings, static (c, on) => c.AnsiWarnings = on),
        // Whether either of ANSI_NULL_DFLT_ON and ANSI_NULL_DFLT_OFF is on, and the bit above which.
        (5, 0x40, static c => c.AnsiNullDefaultOn || c.AnsiNullDefaultOff, static (c, on) => (c.AnsiNullDefaultOn, c.AnsiNullDefaultOff) = (on && c.AnsiNullDefaultOn, on && !c.AnsiNullDefaultOn)),
        (8, 0x02, static c => c.ImplicitTransactions, static (c, on) => c.ImplicitTransactions = on),
    ];

    private static void ReadOptions(SimulatedDbConnection connection, Span<byte> value)
    {
        OptionsBase.CopyTo(value);
        foreach (var (at, bit, get, _) in options)
            value[at] = (byte)(get(connection) ? value[at] | bit : value[at] & ~bit);
        value[8] |= connection.Showplan switch
        {
            ShowplanMode.All => 0x04,
            ShowplanMode.Text => 0x08,
            ShowplanMode.Xml => 0x20,
            _ => 0,
        };
    }

    private static void WriteOptions(SimulatedDbConnection connection, ReadOnlySpan<byte> value)
    {
        foreach (var (at, bit, _, set) in options)
            set(connection, (value[at] & bit) != 0);
        connection.Showplan = (value[8] & 0x2C) switch
        {
            0x04 => ShowplanMode.All,
            0x08 => ShowplanMode.Text,
            0x20 => ShowplanMode.Xml,
            _ => ShowplanMode.None,
        };
    }
}
