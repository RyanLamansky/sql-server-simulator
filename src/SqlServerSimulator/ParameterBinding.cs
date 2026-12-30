using System.Data;
using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using System.Xml;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

/// <summary>
/// A parameter's value as SqlClient would send it: converted to what its
/// <see cref="DbType"/> takes, unwrapped from its
/// <see cref="System.Data.SqlTypes"/> form, read from the stream or reader
/// supplying it, and cut to the parameter's size. Every kind of value against
/// every <see cref="DbType"/> was probed 2026-12-27 through SqlClient 8.0.0
/// over SQL Server 2025.
/// </summary>
internal static class ParameterBinding
{
    /// <summary>
    /// Binds every parameter of <paramref name="command"/> as an execution of
    /// it begins: each stream or reader is read here, and what SqlClient
    /// refuses before it sends anything is refused.
    /// </summary>
    public static void BindAll(SimulatedDbCommand command)
    {
        var parameters = command.Parameters;
        if (parameters.Count == 0)
            return;
        var database = command.Connection?.CurrentDatabase;
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            // What an earlier execution left unreadable goes in as SqlClient
            // holds it, or not at all.
            if (parameter.WideOutput is { } wide)
                parameter.Value = parameter.Direction == ParameterDirection.Output ? null : wide;
            TableValuedParameterBinding.CheckAsClient(parameter, command.CommandType);
            parameter.SentTable = TableValuedParameterSource.AsSent(parameter.HeldValue, database);
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.ReturnValue)
                RefuseUnconvertible(parameter);
            parameter.Bound = TableValuedParameterBinding.CarriesTable(parameter) || parameter.Direction == ParameterDirection.ReturnValue
                ? null
                : Bind(parameter, database, i, command);
            // The endpoint judges what it reads, by its place in the request.
            if (parameter is { FromWire: false, Bound.Value: { IsNotFinite: true } value, Direction: not ParameterDirection.Output })
                throw SimulatedSqlException.RpcValueNotFinite(TableValuedParameterBinding.PlaceInRequest(parameter, command), TableValuedParameterBinding.SentName(parameter), value.Type);
        }
    }

    /// <summary>
    /// The type SqlClient declares <paramref name="parameter"/> with, of its
    /// size, precision and scale or else those of its value, and its value in
    /// that type. <paramref name="ordinal"/> is the parameter's place, which a
    /// refusal names, among those of <paramref name="command"/>, which may call
    /// a procedure, with no text that declares it.
    /// </summary>
    public static BoundParameter Bind(SimulatedDbParameter parameter, Database? database, int ordinal = 0, SimulatedDbCommand? command = null)
    {
        // What the TDS endpoint sends for a CLR type, a sql_variant or a
        // vector is a value already, which no DbType can express.
        if (parameter.Value is SqlValue sent)
            return new(sent.Type, null, sent.Type is SqlVariantSqlType && !sent.IsNull ? SqlValue.FromVariant(InDatabase(sent.AsVariantInner, database)) : sent, returnType: sent.Type);
        var read = parameter.ReadValue ?? Read(parameter);
        parameter.ReadValue = null;
        var raw = parameter.Direction == ParameterDirection.Output ? null : read ?? parameter.Value;
        if (raw is DBNull or INullable { IsNull: true })
            raw = null;
        var dbType = parameter.DbType;
        switch (dbType)
        {
            case DbType.AnsiString or DbType.AnsiStringFixedLength or DbType.Binary or DbType.String or DbType.StringFixedLength:
                return BindSized(parameter, dbType, raw, isRead: read is not null, database, ordinal, called: command is { CommandType: CommandType.StoredProcedure });
            case DbType.DateTime2 or DbType.DateTimeOffset or DbType.Time:
                return BindScaled(parameter, dbType, raw, command);
            case DbType.Decimal:
                return BindDecimal(parameter, raw, command);
            case DbType.Object:
                return new(SqlType.SqlVariant, null, ToVariant(raw, database, parameter));
            default:
                // SqlClient cuts a document as it does any text.
                if (dbType == DbType.Xml && parameter.DeclaredSize > 0 && !parameter.FromWire && raw is not null && (string)Convert(raw, dbType) is var document && document.Length > parameter.DeclaredSize)
                    raw = document[..parameter.DeclaredSize];
                var type = SqlType.GetByDbType(dbType);
                return new(type, null, raw is null ? SqlValue.Null(type) : type.ConvertParameter(Convert(raw, dbType)), returnType: type);
        }
    }

    // SqlClient converts what a return value was given, and an output parameter
    // of a type whose width depends on it, though it sends neither (probed
    // 2026-12-30 with SqlClient 8.0.0).
    private static void RefuseUnconvertible(SimulatedDbParameter parameter)
    {
        if (parameter.FromWire || parameter.HeldValue is null or DBNull or INullable { IsNull: true } or SqlValue || TableValuedParameterBinding.CarriesTable(parameter))
            return;
        var dbType = parameter.DbType;
        if (parameter.Direction == ParameterDirection.Output
            && dbType is not (DbType.AnsiString or DbType.AnsiStringFixedLength or DbType.String or DbType.StringFixedLength or DbType.Binary or DbType.DateTime2 or DbType.DateTimeOffset or DbType.Time))
        {
            return;
        }
        // Refused once, an output parameter's value is left alone from then on,
        // as a max one's is from the start of its second run.
        if (parameter.GaveUpConverting || (parameter.StaysMax && parameter.Direction == ParameterDirection.Output))
            return;
        var target = TargetOf(dbType);
        if (dbType != DbType.Object && !(parameter.HeldValue is Stream ? target == typeof(byte[]) : parameter.HeldValue is TextReader or XmlReader && target == typeof(string)))
        {
            parameter.GaveUpConverting = parameter.Direction == ParameterDirection.Output;
            _ = ConvertTo(parameter.HeldValue, dbType, target);
            parameter.GaveUpConverting = false;
        }
    }

    // A string or binary parameter has two lengths. The text declares it with
    // its size, else the length of the value it was given (0 for one that has
    // none, which is the most the type holds), and the request with the
    // longest of that and what is sent, an output parameter sending nothing;
    // the first cuts what the statement reads and assigns, the second what
    // comes back (probed 2026-12-30 with SqlClient 8.0.0). A procedure's has
    // the second alone. Past what the type holds either is a max type.
    private static BoundParameter BindSized(SimulatedDbParameter parameter, DbType dbType, object? raw, bool isRead, Database? database, int ordinal, bool called)
    {
        var size = isRead || (!parameter.FromWire && parameter.Value is Stream or TextReader or XmlReader) ? SqlType.MaxLengthSentinel : parameter.DeclaredSize;
        if (size == 0 && parameter is { FromWire: false, Direction: ParameterDirection.InputOutput or ParameterDirection.Output, Value: null or DBNull })
            throw new InvalidOperationException($"{TargetOf(dbType).Name}[{ordinal}]: the Size property has an invalid size of 0.");
        var limit = dbType is DbType.String or DbType.StringFixedLength ? 4000 : 8000;
        var given = size;
        if (size == 0 && !parameter.FromWire)
            size = SizeOf(parameter.Value);
        var value = raw is null ? null : Convert(raw, dbType);
        // SqlClient keeps the max type it goes to for as the parameter's own,
        // whatever it is given next (probed 2026-12-30 with SqlClient 8.0.0).
        if ((size < 0 || size > limit || parameter.StaysMax) && !parameter.FromWire)
        {
            size = SqlType.MaxLengthSentinel;
            parameter.KeepMax(dbType = dbType switch
            {
                DbType.AnsiStringFixedLength => DbType.AnsiString,
                DbType.StringFixedLength => DbType.String,
                _ => dbType,
            });
        }
        // What comes back, given what is sent of the value.
        int Requested(int sent) => parameter.FromWire || size < 0 ? size : Math.Max(1, parameter.Direction == ParameterDirection.Output ? given : Math.Max(size, sent));
        if (dbType == DbType.Binary)
        {
            var bytes = (byte[]?)value;
            if (parameter.DeclaredSize > 0 && bytes?.Length > parameter.DeclaredSize)
                bytes = bytes[..parameter.DeclaredSize];
            var returned = VarbinaryOf(Requested(bytes?.Length ?? 0));
            var binary = called ? returned : VarbinaryOf(size);
            return new(binary, binary.length, bytes is null ? SqlValue.Null(binary) : SqlValue.FromVarbinary(binary, bytes), returnType: returned, returnLength: returned.length);

            VarbinarySqlType VarbinaryOf(int length) => VarbinarySqlType.Get(length < 0 || length > limit ? SqlType.MaxLengthSentinel : length == 0 ? limit : length);
        }

        var text = (string?)value;
        if (parameter.DeclaredSize > 0 && text?.Length > parameter.DeclaredSize)
            text = text[..parameter.DeclaredSize];
        var collation = database?.Collation ?? Collation.Baseline;
        // SqlClient's encoder of an East Asian code page keeps a look-alike of
        // a character it lacks where the server's conversion has none (probed
        // 2026-12-27 through SqlClient 8.0.0, 115 characters in 14 collations).
        if (text is not null && !parameter.FromWire && dbType is DbType.AnsiString or DbType.AnsiStringFixedLength
            && collation is { StorageEncoding.IsSingleByte: false, AnsiCodePage: not (0 or 65001) } && Encoding.GetEncoding(collation.AnsiCodePage) is var client)
        {
            text = client.GetString(client.GetBytes(text));
        }
        // A varchar's size is in bytes, which a code page may need more of
        // than the value has characters.
        var ansi = dbType is DbType.AnsiString or DbType.AnsiStringFixedLength;
        int BytesOf(ReadOnlySpan<char> of) => collation.StorageEncoding.IsSingleByte ? of.Length : collation.StorageEncoding.GetByteCount(of);
        var sent = text is null ? 0 : ansi ? BytesOf(text) : text.Length;
        var (requested, requestedSize) = TypeOf(Requested(sent));
        if (ansi && size >= 0)
        {
            // The text's declaration reads an output parameter's value too, as
            // far as its size.
            var read = text is not null ? sent : 0;
            if (text is null && !parameter.FromWire && !parameter.GaveUpConverting && parameter.Direction == ParameterDirection.Output && parameter.Value is not (null or DBNull or INullable { IsNull: true }))
            {
                var held = (string)ConvertTo(parameter.Value, dbType, typeof(string));
                read = BytesOf(given > 0 && given < held.Length ? held.AsSpan(0, given) : held);
            }
            size = Math.Max(size, read);
        }
        (var type, size) = called ? (requested, requestedSize) : TypeOf(size);
        // A byte's text, whose length SqlClient takes for 1.
        if (text is not null && size > 0 && text.Length > size)
            text = text[..size];

        (SqlType Type, int Size) TypeOf(int length)
        {
            length = length < 0 || length > limit ? SqlType.MaxLengthSentinel : length == 0 ? limit : length;
            return (dbType switch
            {
                DbType.AnsiStringFixedLength when length > 0 => CharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
                DbType.StringFixedLength when length > 0 => NCharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
                DbType.AnsiString or DbType.AnsiStringFixedLength => VarcharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
                _ => NVarcharSqlType.Get(length, collation, Coercibility.CoercibleDefault),
            }, length);
        }

        return new(
            type,
            type is CharSqlType or NCharSqlType ? null : size,
            text is null ? SqlValue.Null(type) : type switch
            {
                NVarcharSqlType national => SqlValue.FromNVarchar(national, text),
                VarcharSqlType varchar when System.Text.Ascii.IsValid(text) => SqlValue.FromVarchar(varchar, text),
                // What the code page lacks is lost here, as the client's
                // encoding of it loses it.
                _ => Parser.Expressions.Cast.ApplyCoercion(SqlValue.FromNVarchar(text), type, size),
            },
            returnType: requested,
            returnLength: requested is CharSqlType or NCharSqlType ? null : requestedSize);
    }

    // A time cuts to its scale rather than rounding, and a scale of 0 is none
    // given; but SqlClient loses the type of an output parameter that has only
    // its value's, and asks for whole seconds back.
    private static BoundParameter BindScaled(SimulatedDbParameter parameter, DbType dbType, object? raw, SimulatedDbCommand? command)
    {
        var scale = parameter.Scale == 0 ? 7 : parameter.Scale;
        var value = raw is null ? null : Convert(raw, dbType);
        if (scale > 7)
        {
            throw raw is null ? PrecisionOrScaleInvalid(parameter, command, dbType == DbType.Time ? (byte)0x29 : dbType == DbType.DateTime2 ? (byte)0x2A : (byte)0x2B)
                : new ArgumentException($"Scale value '{scale}' is either less than 0 or greater than the maximum allowed scale of 7.");
        }
        var type = TypeOf(scale);
        var returned = TypeOf(parameter.FromWire || (parameter.Direction == ParameterDirection.Output && !parameter.HasDbType) ? parameter.Scale : scale);
        if (value is null)
            return new(type, null, SqlValue.Null(type), returnType: returned);
        if (scale != 7)
        {
            var unit = (long)Math.Pow(10, 7 - scale);
            value = value switch
            {
                DateTime moment => moment.AddTicks(-(moment.Ticks % unit)),
                DateTimeOffset moment => moment.AddTicks(-(moment.Ticks % unit)),
                TimeSpan time => new TimeSpan(time.Ticks - (time.Ticks % unit)),
                TimeOnly time => new TimeSpan(time.Ticks - (time.Ticks % unit)),
                _ => value,
            };
        }
        return new(type, null, type.ConvertParameter(value), returnType: returned);

        SqlType TypeOf(int digits) => dbType switch
        {
            DbType.DateTime2 => SqlType.GetDateTime2(digits),
            DbType.Time => SqlType.GetTime(digits),
            _ => SqlType.GetDateTimeOffset(digits),
        };
    }

    private static SimulatedSqlException PrecisionOrScaleInvalid(SimulatedDbParameter parameter, SimulatedDbCommand? command, byte token) =>
        SimulatedSqlException.RpcPrecisionOrScaleInvalid(command is null ? 1 : TableValuedParameterBinding.PlaceInRequest(parameter, command), parameter.ParameterName, token);

    // A decimal is of its parameter's precision and scale, each one left at 0
    // its value's, which rounds to the scale and is refused past the precision.
    private static BoundParameter BindDecimal(SimulatedDbParameter parameter, object? raw, SimulatedDbCommand? command)
    {
        int precision = parameter.Precision, scale = parameter.Scale;
        Decimal38 value = default;
        switch (raw)
        {
            case null:
                precision = precision == 0 ? 29 : precision;
                break;
            // The TDS endpoint's carries the scale it was sent with.
            case Decimal38 sent:
                value = sent;
                break;
            case decimal sent when parameter.FromWire:
                value = Decimal38.FromDotNetDecimal(sent);
                break;
            default:
                var number = raw is SqlDecimal given ? given : new SqlDecimal((decimal)Convert(raw, DbType.Decimal));
                if (precision == 0)
                    precision = number.Precision;
                if (scale == 0)
                {
                    scale = number.Scale;
                }
                else if (scale != number.Scale)
                {
                    number = SqlDecimal.AdjustScale(number, scale - number.Scale, fRound: true);
                }
                value = Clr.ClrTypeMarshaller.FromSqlDecimal(number);
                // A zero goes as it is, for the server to refuse a scale past
                // its precision.
                if (number.Precision > precision && value.Magnitude != 0)
                    throw new ArgumentException($"Parameter value '{number}' is out of range.");
                break;
        }
        if (scale > precision || precision > Decimal38.MaxPrecision)
            throw PrecisionOrScaleInvalid(parameter, command, 0x6C);
        var type = SqlType.GetDecimal(precision, scale);
        return new(type, null, raw is null ? SqlValue.Null(type) : SqlValue.FromDecimal(type, value), returnType: type);
    }

    /// <summary>
    /// What <paramref name="parameter"/>'s value gives to read, from where it
    /// stands to its end or the parameter's size: a stream's bytes for a binary
    /// type, a <see cref="TextReader"/>'s or <see cref="XmlReader"/>'s text for
    /// a character one or <c>xml</c>. Null for any other value. Read once an
    /// execution, so a second one finds it at its end, as SqlClient's does.
    /// </summary>
    private static object? Read(SimulatedDbParameter parameter)
    {
        if (!IsRead(parameter))
            return null;
        var limit = parameter.DeclaredSize > 0 ? parameter.DeclaredSize : int.MaxValue;
        switch (parameter.Value, TargetOf(parameter.DbType))
        {
            case (Stream stream, var target) when target == typeof(byte[]):
                using (var bytes = new MemoryStream())
                {
                    var buffer = new byte[8192];
                    while (bytes.Length < limit && stream.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - bytes.Length)) is > 0 and var count)
                        bytes.Write(buffer, 0, count);
                    return bytes.ToArray();
                }
            case (TextReader reader, var target) when target == typeof(string):
                var text = new StringBuilder();
                var characters = new char[4096];
                while (text.Length < limit && reader.Read(characters, 0, Math.Min(characters.Length, limit - text.Length)) is > 0 and var read)
                    _ = text.Append(characters, 0, read);
                return TextRead(parameter, text.ToString());
            case (XmlReader reader, var target) when target == typeof(string):
                var document = TextOf(reader);
                return document.Length > limit ? document[..limit] : document;
            default:
                return null;
        }
    }

    /// <summary>Whether <paramref name="parameter"/>'s value is read as an execution begins, being a stream or reader.</summary>
    private static bool IsRead(SimulatedDbParameter parameter) =>
        parameter.HeldValue is Stream or TextReader or XmlReader && parameter.Direction is not (ParameterDirection.Output or ParameterDirection.ReturnValue);

    /// <summary>Whether an asynchronous execution has a stream or a text reader to read first.</summary>
    public static bool ReadsAsynchronously(SimulatedDbParameterCollection parameters)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            if (parameters[i] is { HeldValue: Stream or TextReader } parameter && IsRead(parameter))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Reads what an asynchronous execution's streams and text readers give,
    /// without blocking its caller: a request's body, for one, refuses to be
    /// read any other way.
    /// </summary>
    public static async Task ReadAsync(SimulatedDbParameterCollection parameters, CancellationToken cancellationToken)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (!IsRead(parameter))
                continue;
            var limit = parameter.DeclaredSize > 0 ? parameter.DeclaredSize : int.MaxValue;
            switch (parameter.Value, TargetOf(parameter.DbType))
            {
                case (Stream stream, var target) when target == typeof(byte[]):
                    using (var bytes = new MemoryStream())
                    {
                        var buffer = new byte[8192];
                        while (bytes.Length < limit && await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, limit - bytes.Length)), cancellationToken).ConfigureAwait(false) is > 0 and var count)
                            await bytes.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                        parameter.ReadValue = bytes.ToArray();
                    }
                    break;
                case (TextReader reader, var target) when target == typeof(string):
                    var text = new StringBuilder();
                    var characters = new char[4096];
                    while (text.Length < limit && await reader.ReadAsync(characters.AsMemory(0, Math.Min(characters.Length, limit - text.Length)), cancellationToken).ConfigureAwait(false) is > 0 and var read)
                        _ = text.Append(characters, 0, read);
                    parameter.ReadValue = TextRead(parameter, text.ToString());
                    break;
            }
        }
    }

    // SqlClient sends a reader's text without saying how it is encoded, which
    // the server's parser of xml then trips over.
    private static string TextRead(SimulatedDbParameter parameter, string text) =>
        parameter.DbType != DbType.Xml || text.Length == 0 ? text
            : throw SimulatedSqlException.XmlParsingFailed(XmlParseError.IllegalXmlCharacter, 1, 2);

    /// <summary>
    /// Hands <paramref name="value"/>, what the statement left an output
    /// parameter holding, to the caller: in its
    /// <see cref="System.Data.SqlTypes"/> form where the parameter was given
    /// one, and at the length or scale the request asked for it at
    /// (<see cref="BoundParameter.ReturnType"/>). Returns the error of a value
    /// that doesn't convert to what a request over the network asks for.
    /// </summary>
    public static SimulatedSqlException? WriteBack(SimulatedDbParameter parameter, SqlValue value, bool isNumeric = false)
    {
        if (parameter.Bound is { ReturnType: { } returned } bound && value.Type != returned)
        {
            // A request over the network may ask for another type than its text
            // declares, which the server converts to (captured 2026-12-30 from
            // SQL Server 2025: a varchar(10) asked for as nvarchar or int comes
            // back as it, and one that doesn't convert is Msg 8114 state 2).
            try
            {
                if (parameter.FromWire)
                    value = Simulation.BindParameterValue(value, returned, bound.ReturnLength, procedure: "");
                else if (!value.IsNull && value.Type.GetType() == returned.GetType())
                    value = Parser.Expressions.Cast.ApplyCoercion(value, returned, bound.ReturnLength);
            }
            catch (SimulatedSqlException refused) when (parameter.FromWire)
            {
                if (refused.Number == 8114)
                    refused = SimulatedSqlException.OutputParameterConversionFailed(value.Type, isNumeric, returned, toNumeric: returned is DecimalSqlType);
                refused.PreserveDiagnostics(0, "");
                return refused;
            }
        }
        if (parameter.HoldsBack(value))
            return null;
        if (parameter.Direction != ParameterDirection.ReturnValue)
            parameter.OutputSqlValue = value;
        // The TDS endpoint sends the engine's value, which .NET's types can't
        // always hold.
        if (parameter.FromWire)
            return null;
        try
        {
            parameter.Value = parameter.InProviderForm && parameter.Direction != ParameterDirection.ReturnValue ? SimulatedDbDataReader.ProviderValue(value)
                : value.IsNull ? DBNull.Value
                : SimulatedDbDataReader.ClientValue(value);
        }
        catch (OverflowException)
        {
            parameter.Value = null;
            parameter.WideOutput = (SqlDecimal)SimulatedDbDataReader.ProviderValue(value);
        }
        return null;
    }

    /// <summary>The <see cref="SimulatedDbParameter.Size"/> SqlClient tells of a parameter given only <paramref name="value"/>: a string's or binary's length, and 1 for a byte or a character.</summary>
    public static int SizeOf(object? value) => value switch
    {
        string text => text.Length,
        byte[] bytes => bytes.Length,
        char[] characters => characters.Length,
        SqlString { IsNull: false } text => text.Value.Length,
        SqlChars { IsNull: false } text => (int)text.Length,
        SqlBinary { IsNull: false } bytes => bytes.Length,
        SqlBytes { IsNull: false } bytes => (int)bytes.Length,
        byte or char => 1,
        _ => 0,
    };

    /// <summary>The <see cref="DbType"/> SqlClient infers for a parameter given only <paramref name="value"/>.</summary>
    public static DbType Infer(object? value) => value switch
    {
        null or DBNull or char[] or SqlString or SqlChars or TextReader => DbType.String,
        byte[] or Stream or SqlBinary or SqlBytes => DbType.Binary,
        XmlReader or SqlXml => DbType.Xml,
        DateOnly => DbType.Date,
        DateTimeOffset => DbType.DateTimeOffset,
        TimeOnly or TimeSpan => DbType.Time,
        Guid or SqlGuid => DbType.Guid,
        SqlInt32 => DbType.Int32,
        SqlInt64 => DbType.Int64,
        SqlInt16 => DbType.Int16,
        SqlByte => DbType.Byte,
        SqlBoolean => DbType.Boolean,
        SqlDecimal => DbType.Decimal,
        SqlMoney => DbType.Currency,
        SqlDouble => DbType.Double,
        SqlSingle => DbType.Single,
        SqlDateTime => DbType.DateTime,
        // An enum's type code is its underlying type's.
        _ => Type.GetTypeCode(value.GetType()) switch
        {
            TypeCode.Boolean => DbType.Boolean,
            TypeCode.Byte => DbType.Byte,
            TypeCode.Char or TypeCode.String => DbType.String,
            TypeCode.DateTime => DbType.DateTime,
            TypeCode.Decimal => DbType.Decimal,
            TypeCode.Double => DbType.Double,
            TypeCode.Int16 => DbType.Int16,
            TypeCode.Int32 => DbType.Int32,
            TypeCode.Int64 => DbType.Int64,
            TypeCode.Single => DbType.Single,
            TypeCode.SByte or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64 =>
                throw new ArgumentException($"The parameter data type of {value.GetType().Name} is invalid."),
            _ => throw NoMapping(value),
        },
    };

    private static ArgumentException NoMapping(object value) =>
        new($"No mapping exists from object type {value.GetType().FullName} to a known managed provider native type.");

    // The CLR type SqlClient converts a value of each type to.
    private static Type TargetOf(DbType dbType) => dbType switch
    {
        DbType.Binary => typeof(byte[]),
        DbType.Boolean => typeof(bool),
        DbType.Byte => typeof(byte),
        DbType.Currency or DbType.Decimal => typeof(decimal),
        DbType.Date or DbType.DateTime or DbType.DateTime2 => typeof(DateTime),
        DbType.DateTimeOffset => typeof(DateTimeOffset),
        DbType.Double => typeof(double),
        DbType.Guid => typeof(Guid),
        DbType.Int16 => typeof(short),
        DbType.Int32 => typeof(int),
        DbType.Int64 => typeof(long),
        DbType.Object => typeof(object),
        DbType.Single => typeof(float),
        DbType.Time => typeof(TimeSpan),
        _ => typeof(string),
    };

    // What SqlClient converts a value to before it sends it.
    private static object Convert(object raw, DbType dbType)
    {
        // What the client's own types refuse, before anything is sent (probed
        // 2026-12-27 with SqlClient 8.0.0).
        static object InClientRange(object value, DbType dbType)
        {
            // Its datetime rounds the last instants of 9999 past the type, and
            // DateTime.MaxValue alone to the type's last.
            if (dbType == DbType.DateTime && value is DateTime { Year: < 1753 or 9999 } moment)
                _ = new SqlDateTime(moment);
            if (dbType == DbType.DateTime && value is DateTime latest && latest == DateTime.MaxValue)
                return SqlDateTime.MaxValue.Value;
            else if (dbType == DbType.Currency && value is decimal and (> 922337203685477.5807m or < -922337203685477.5808m) and var amount)
                _ = new SqlMoney(amount);
            return value;
        }

        var converted = ConvertTo(raw, dbType, TargetOf(dbType));
        return converted is TimeSpan ofDay ? TimeOfDay(ofDay) : InClientRange(converted, dbType);
    }

    // The conversion alone, whatever range the type has.
    private static object ConvertTo(object raw, DbType dbType, Type target)
    {
        if (raw.GetType() == target)
            return raw;
        try
        {
            return raw switch
            {
                SqlString text when target == typeof(string) => text.Value,
                SqlChars text when target == typeof(string) => new string(text.Value),
                SqlXml document when target == typeof(string) => document.Value,
                char[] characters when target == typeof(string) => new string(characters),
                SqlBinary bytes when target == typeof(byte[]) => bytes.Value,
                SqlBytes bytes when target == typeof(byte[]) => bytes.Value,
                SqlInt32 number when target == typeof(int) => number.Value,
                SqlInt64 number when target == typeof(long) => number.Value,
                SqlInt16 number when target == typeof(short) => number.Value,
                SqlByte number when target == typeof(byte) => number.Value,
                SqlBoolean flag when target == typeof(bool) => flag.Value,
                SqlDecimal number when dbType == DbType.Decimal => number.Value,
                SqlMoney money when dbType == DbType.Currency => money.Value,
                SqlDouble number when target == typeof(double) => number.Value,
                SqlSingle number when target == typeof(float) => number.Value,
                SqlDateTime moment when dbType == DbType.DateTime => moment.Value,
                SqlGuid guid when target == typeof(Guid) => guid.Value,
                INullable => throw new InvalidCastException(),
                // Those the types themselves tell apart: a date from a
                // DateOnly, a time from a TimeOnly.
                DateOnly when dbType == DbType.Date => raw,
                TimeOnly when dbType == DbType.Time => raw,
                DateTime when target == typeof(DateTimeOffset) => raw,
                double or float when target == typeof(decimal) => BinaryFloatToDecimal.FromParameter(raw),
                string text when dbType == DbType.Currency => decimal.Parse(text, NumberStyles.Currency, CultureInfo.InvariantCulture),
                string text when target == typeof(TimeSpan) => TimeSpan.Parse(text, CultureInfo.InvariantCulture),
                string text when target == typeof(DateTimeOffset) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture),
                _ => System.Convert.ChangeType(raw, target, CultureInfo.InvariantCulture),
            };
        }
        catch (Exception refused) when (refused is InvalidCastException or NotSupportedException or FormatException or OverflowException)
        {
            var message = $"Failed to convert parameter value from a {raw.GetType().Name} to a {target.Name}.";
            throw refused switch
            {
                FormatException => new FormatException(message, refused),
                OverflowException => new OverflowException(message, refused),
                _ => new InvalidCastException(message, refused),
            };
        }
    }

    private static TimeSpan TimeOfDay(TimeSpan time) => time >= TimeSpan.Zero && time.Days == 0 ? time
        : throw new OverflowException($"SqlDbType.Time overflow.  Value '{time}' is out of range.  Must be between 00:00:00.0000000 and 23:59:59.9999999.");

    /// <summary>
    /// A <c>sql_variant</c> parameter's value, whose base type is the one
    /// inferred for it. SqlClient sends <see cref="SqlBytes"/> and
    /// <see cref="SqlChars"/> as NULL and <see cref="SqlXml"/> as empty text,
    /// text of more than the 4,000 characters <c>nvarchar</c> holds as
    /// <c>varchar</c>, and refuses what is longer than that holds, whatever the
    /// parameter's size cuts it to (probed 2026-12-30 with SqlClient 8.0.0).
    /// </summary>
    private static SqlValue ToVariant(object? raw, Database? database, SimulatedDbParameter parameter)
    {
        if (SizeOf(raw) is var length && length > 8000)
            throw new InvalidOperationException($"Parameter '{parameter.ParameterName}' exceeds the size limit for the sql_variant datatype.");
        if (parameter.DeclaredSize > 0 && parameter.DeclaredSize < length)
        {
            raw = raw switch
            {
                string text => text[..parameter.DeclaredSize],
                SqlString { IsNull: false } text => text.Value[..parameter.DeclaredSize],
                byte[] bytes => bytes[..parameter.DeclaredSize],
                SqlBinary { IsNull: false } bytes => bytes.Value[..parameter.DeclaredSize],
                _ => raw,
            };
        }
        if (length > 4000 && (raw as string ?? (raw is SqlString { IsNull: false } held ? held.Value : null)) is { } characters)
        {
            var type = VarcharSqlType.Get(characters.Length, database?.Collation ?? Collation.Baseline, Coercibility.CoercibleDefault);
            return SqlValue.FromVariant(Parser.Expressions.Cast.ApplyCoercion(SqlValue.FromNVarchar(characters), type, characters.Length));
        }
        switch (raw)
        {
            case null or SqlBytes or SqlChars:
                return SqlValue.Null(SqlType.SqlVariant);
            case SqlXml:
                return SqlValue.FromVariant(SqlValue.FromNVarchar(""));
            case char:
                throw new ArgumentException("The parameter data type of Char is invalid.");
            case char[] or Stream or TextReader or XmlReader:
                throw NoMapping(raw);
            default:
                var dbType = Infer(raw);
                var converted = raw is SqlDecimal wide ? wide.Value : Convert(raw, dbType);
                return SqlValue.FromVariant(converted is decimal number && dbType == DbType.Decimal
                    ? SqlValue.FromDecimal(SqlType.GetDecimal(Decimal38.MaxPrecision, number.Scale), number)
                    : InDatabase(SqlType.GetByDbType(dbType).ConvertParameter(converted), database));
        }
    }

    /// <summary><paramref name="value"/> as a <c>sql_variant</c>, of the type inferred for it.</summary>
    public static SqlValue VariantOf(object value) => ToVariant(value, database: null, new SimulatedDbParameter());

    // A variant's text is in the database's collation, as any parameter's.
    private static SqlValue InDatabase(SqlValue value, Database? database)
    {
        var type = database is null ? value.Type : Simulation.InDatabaseCollation(value.Type, database);
        return ReferenceEquals(type, value.Type) ? value : value.CoerceTo(type);
    }

    private static string TextOf(XmlReader reader)
    {
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            if (reader.ReadState == ReadState.Initial)
                _ = reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.XmlDeclaration)
                    _ = reader.Read();
                else
                    writer.WriteNode(reader, defattr: true);
            }
        }
        return text.ToString();
    }
}

/// <summary>A parameter as its statement finds it: the type its declaration gives, the length that type holds of what is assigned to it, and its value.</summary>
internal readonly struct BoundParameter(SqlType type, int? maxLength, SqlValue value, (XmlSchemaCollection Collection, bool Document)? xml = null, SqlType? returnType = null, int? returnLength = null)
{
    public readonly SqlType Type = type;

    public readonly int? MaxLength = maxLength;

    public readonly SqlValue Value = value;

    /// <summary>
    /// The type the request asks for an output value back in, where its length
    /// or scale may be another than <see cref="Type"/>'s, and that length.
    /// </summary>
    public readonly SqlType? ReturnType = returnType;

    public readonly int? ReturnLength = returnLength;

    /// <summary>The collection a client's <c>xml(…)</c> declaration types it by, and whether as a document.</summary>
    public readonly (XmlSchemaCollection Collection, bool Document)? Xml = xml;
}
