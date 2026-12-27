using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SqlServerSimulator.Storage;

[module: SuppressMessage("Microsoft.Design", "CA1065:DoNotRaiseExceptionsInUnexpectedLocations", Scope = "member", Target = "~P:SqlServerSimulator.SimulatedDbParameter.DbType", Justification = "Mirrors SqlParameter inference: a CLR Value with no DbType mapping is surfaced as ArgumentException at property read, not later at command execution.")]
[module: SuppressMessage("Microsoft.Design", "CA1065:DoNotRaiseExceptionsInUnexpectedLocations", Scope = "member", Target = "~P:SqlServerSimulator.SimulatedDbParameter.Value", Justification = "SqlParameter's getter refuses a decimal .NET's can't hold, where the execution that left it succeeded.")]

namespace SqlServerSimulator;

/// <summary>
/// Provider-agnostic <see cref="DbParameter"/> for the simulator's command
/// pipeline. Mirrors enough of <c>Microsoft.Data.SqlClient.SqlParameter</c>'s
/// shape (<see cref="TypeName"/>, defaulted <see cref="SourceColumn"/>) that
/// consumers can downcast a base-typed <see cref="DbParameter"/> the same way
/// they would against a <c>SqlConnection</c>'s parameters.
/// </summary>
/// <remarks>
/// EF Core's SqlServer provider downcasts <see cref="DbParameter"/> to
/// <c>SqlParameter</c> in type mappings that set a non-default
/// <c>SqlDbType</c>. The simulator inherits abstract <see cref="DbParameter"/>
/// (since <c>SqlParameter</c> is sealed) and stays free of
/// <c>Microsoft.Data.SqlClient</c>, so those casts throw at <c>SaveChanges</c>.
/// Raw <c>DbCommand</c> + <see cref="DbType"/> usage is unaffected, as are
/// the EF Core mappings whose default <c>SqlDbType</c> matches the column's
/// type (e.g. <see cref="DateTime"/> → <c>datetime2(N)</c>,
/// <see cref="DateTimeOffset"/> → <c>datetimeoffset(N)</c>). The seven
/// pairs that historically broke — <see cref="DateTime"/> → <c>date</c>,
/// <see cref="DateTime"/> → <c>smalldatetime</c>, <see cref="DateOnly"/>
/// → <c>date</c>, <see cref="TimeOnly"/> / <see cref="TimeSpan"/> →
/// <c>time(N)</c>, and <see cref="decimal"/> → <c>money</c> /
/// <c>smallmoney</c> — are unblocked by the
/// <c>SqlServerSimulator.EFCore</c> adapter, which registers a type-mapping
/// plugin that substitutes provider-agnostic mappings on the affected
/// pairs. Without the adapter (plain <c>UseSqlServer</c>) those casts
/// still throw.
/// </remarks>
public sealed class SimulatedDbParameter : DbParameter
{
    private DbType? dbType;

    /// <summary>
    /// The typed engine value written back to an output-direction parameter
    /// at end of batch, alongside the CLR conversion stored in
    /// <see cref="Value"/>. The TDS listener's RETURNVALUE writer reads it
    /// for <c>sql_variant</c> / CLR-UDT parameters, whose wire form needs
    /// the inner type identity (variant base type, UDT kind) that the CLR
    /// object no longer carries.
    /// </summary>
    internal SqlValue? OutputSqlValue;

    /// <summary>What an asynchronous execution read ahead from a <see cref="Value"/> that is a stream or reader, for its binding to take.</summary>
    internal object? ReadValue;

    /// <summary>What the running execution bound (<see cref="ParameterBinding.BindAll"/>); null for a table-valued parameter and a return value.</summary>
    internal BoundParameter? Bound;

    /// <summary>Whether the TDS endpoint made the parameter, of the type a client sent, which has passed the client's own checks.</summary>
    internal bool FromWire;

    // A decimal value the linked-server provider sends as numeric, which the
    // remote parameter reports (EXEC ... AT).
    internal bool SpelledNumeric;

    /// <inheritdoc/>
    /// <remarks>
    /// Unset, it is inferred from <see cref="Value"/> as SqlClient infers a
    /// parameter's type: a <see cref="DateTime"/> is
    /// <see cref="DbType.DateTime"/> — <c>datetime</c>, not
    /// <c>datetime2</c> — a <see cref="DBNull"/>, a <see cref="string"/>, a
    /// <see cref="char"/>, a character array or a <see cref="TextReader"/> is
    /// <see cref="DbType.String"/>, a <see cref="Stream"/>
    /// <see cref="DbType.Binary"/>, an <see cref="System.Xml.XmlReader"/>
    /// <see cref="DbType.Xml"/>, an enum its underlying type and a
    /// <see cref="System.Data.SqlTypes"/> value the type it is named for; an
    /// <see cref="sbyte"/> or an unsigned integer has no type at all, raising
    /// <see cref="ArgumentException"/>, as does setting the type of one or
    /// <see cref="DbType.VarNumeric"/>.
    /// </remarks>
    public override DbType DbType
    {
        get => this.dbType ?? ParameterBinding.Infer(this.HeldValue);
        set => this.dbType = value is not (DbType.SByte or DbType.UInt16 or DbType.UInt32 or DbType.UInt64 or DbType.VarNumeric) ? value
            : throw new ArgumentException($"No mapping exists from DbType {value} to a known SqlDbType.");
    }

    /// <inheritdoc/>
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;

    /// <inheritdoc/>
    public override bool IsNullable { get; set; }

    /// <inheritdoc/>
    /// <remarks>
    /// Mirrors ADO.NET: an unset or null-assigned name reads back as the empty
    /// string, never null. Native DB-Library RPC callers (pymssql / FreeTDS)
    /// send unnamed positional procedure parameters, which surface here as the
    /// empty name and bind by position.
    /// </remarks>
    [AllowNull]
    public override string ParameterName
    {
        get => field ?? string.Empty;
        set => field = value ?? string.Empty;
    }

    /// <summary>
    /// The length the parameter is declared with, in characters or bytes, which
    /// a longer <see cref="Value"/> is cut to as it is sent and an output value
    /// as it comes back; -1, or one past what the type holds, declares a
    /// <c>max</c> type. 0 takes the length of the value, and an output
    /// parameter without a value is refused with an
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    public override int Size { get; set; }

    /// <summary>
    /// The precision a <see cref="DbType.Decimal"/> parameter is declared
    /// with, 0 taking its value's; a value of more digits is refused with an
    /// <see cref="ArgumentException"/>.
    /// </summary>
    public override byte Precision { get; set; }

    /// <summary>
    /// The scale a <see cref="DbType.Decimal"/> parameter is declared with,
    /// which its value is rounded to, or the fractional digits of a
    /// <see cref="DbType.DateTime2"/>, <see cref="DbType.DateTimeOffset"/> or
    /// <see cref="DbType.Time"/> one, which its value is cut to; 0 takes the
    /// value's scale and all 7 digits.
    /// </summary>
    public override byte Scale { get; set; }

    /// <inheritdoc/>
    [AllowNull]
    public override string SourceColumn { get; set; } = "";

    /// <inheritdoc/>
    public override bool SourceColumnNullMapping { get; set; }

    /// <summary>An output <c>decimal</c> of more digits than .NET's holds, which reading <see cref="Value"/> refuses, as SqlClient's does, rather than the execution that left it.</summary>
    internal System.Data.SqlTypes.SqlDecimal? WideOutput;

    private object? value;

    /// <summary>What the parameter holds, <see cref="WideOutput"/> included, which reading <see cref="Value"/> refuses.</summary>
    internal object? HeldValue => this.WideOutput is { } wide ? wide : this.value;

    /// <inheritdoc/>
    public override object? Value
    {
        get => this.WideOutput is null ? this.value : throw new OverflowException("Conversion overflows.");
        set
        {
            this.value = value;
            this.WideOutput = null;
        }
    }

    /// <summary>
    /// User-defined-table-type name (<c>schema.name</c>) for a table-valued
    /// parameter. Defaults to the empty string, matching
    /// <c>SqlParameter.TypeName</c>. The simulator's command-execution path
    /// reads this alongside <see cref="DbParameter.Value"/>: when both a
    /// non-empty <c>TypeName</c> and a <see cref="DataTable"/> /
    /// <see cref="IDataReader"/>-typed <see cref="DbParameter.Value"/>
    /// are present, the parameter binds as a TVP rather than a scalar.
    /// </summary>
    [AllowNull]
    public string TypeName { get; set; } = "";

    /// <inheritdoc/>
    public override void ResetDbType() => this.dbType = null;
}
