using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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
public sealed class SimulatedDbParameter : DbParameter, IDbDataParameter, ICloneable
{
    private DbType? dbType;

    /// <summary>Whether <see cref="DbType"/> was set rather than left to the value.</summary>
    internal bool HasDbType => this.dbType is not null;

    /// <summary>The collection the parameter is in, which no other takes it from.</summary>
    internal SimulatedDbParameterCollection? Owner;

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

    /// <summary>The table the running execution sends for it (<see cref="TableValuedParameterSource"/>), null for a value that is none.</summary>
    internal TableValuedParameterData? SentTable;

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
        get => this.dbType ?? this.typeAsDelivered ?? this.InferDbType();
        set
        {
            // The type it has already leaves it a max one (probed 2026-12-30
            // with SqlClient 8.0.0).
            this.StaysMax &= value == this.dbType;
            this.dbType = value is not (DbType.SByte or DbType.UInt16 or DbType.UInt32 or DbType.UInt64 or DbType.VarNumeric) ? value
                : throw new ArgumentException($"No mapping exists from DbType {value} to a known SqlDbType.");
        }
    }

    /// <summary>Whether an execution sent the parameter as a max type, which it is from then on.</summary>
    internal bool StaysMax;

    /// <summary>Makes the parameter a max one of <paramref name="type"/> (<see cref="StaysMax"/>).</summary>
    internal void KeepMax(DbType type) => (this.dbType, this.StaysMax) = (type, true);

    /// <summary>Whether an execution refused the output parameter's own value, which those after it pass over.</summary>
    internal bool GaveUpConverting;

    // SqlClient takes a character or an array of them for a string from here on.
    private DbType InferDbType()
    {
        if (this.value is char character)
            this.value = character.ToString();
        else if (this.value is char[] characters)
            this.value = new string(characters);
        return ParameterBinding.Infer(this.HeldValue);
    }

    /// <inheritdoc/>
    public override ParameterDirection Direction
    {
        get;
        set => field = ClientEnumeration.Defined(value);
    } = ParameterDirection.Input;

    /// <inheritdoc/>
    public override bool IsNullable { get; set; }

    /// <inheritdoc/>
    /// <remarks>
    /// Mirrors ADO.NET: an unset or null-assigned name reads back as the empty
    /// string, never null, until a collection it is added to names it
    /// <c>Parameter1</c> and so on, as SqlClient's does.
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
    /// <c>max</c> type. Unset, it is the length of the value, and an output
    /// parameter without a value is refused with an
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    public override int Size
    {
        get => this.DeclaredSize != 0 ? this.DeclaredSize : ParameterBinding.SizeOf(this.HeldValue);
        set => this.DeclaredSize = value >= -1 ? value : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Invalid parameter Size value '{value}'. The value must be greater than or equal to 0."));
    }

    /// <summary>The size that was set, 0 for none.</summary>
    internal int DeclaredSize;

    /// <summary>
    /// The precision a <see cref="DbType.Decimal"/> parameter is declared
    /// with, 0 taking its value's; a value of more digits is refused with an
    /// <see cref="ArgumentException"/>, as a precision past 38 is.
    /// </summary>
    public override byte Precision
    {
        get => field == 0 && this.TypedDecimal is { } value ? value.Precision : field;
        set => field = value <= 38 || this.DbType != DbType.Decimal ? value : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Precision value '{value}' is either less than 0 or greater than the maximum allowed precision of 38."));
    }

    /// <summary>
    /// The scale a <see cref="DbType.Decimal"/> parameter is declared with,
    /// which its value is rounded to, or the fractional digits of a
    /// <see cref="DbType.DateTime2"/>, <see cref="DbType.DateTimeOffset"/> or
    /// <see cref="DbType.Time"/> one, which its value is cut to; 0 takes the
    /// value's scale and all 7 digits.
    /// </summary>
    public override byte Scale
    {
        get => field == 0 && this.TypedDecimal is { } value ? value.Scale : field;
        set;
    }

    // The value of a parameter whose type was set to decimal, which tells its
    // precision and scale where none was.
    private System.Data.SqlTypes.SqlDecimal? TypedDecimal => this.dbType != DbType.Decimal ? null : this.value switch
    {
        decimal value => new System.Data.SqlTypes.SqlDecimal(value),
        System.Data.SqlTypes.SqlDecimal { IsNull: false } value => value,
        _ => null,
    };

    /// <inheritdoc/>
    [AllowNull]
    public override string SourceColumn { get; set; } = "";

    /// <inheritdoc/>
    public override bool SourceColumnNullMapping { get; set; }

    /// <inheritdoc/>
    public override DataRowVersion SourceVersion
    {
        get;
        set => field = ClientEnumeration.Defined(value);
    } = DataRowVersion.Current;

    // What a running batch has left in an output parameter, which the client
    // sees once it is past the last result.
    private bool holding;
    private SqlValue? held;

    // The type the running batch's parameter took from its value, and, once a
    // batch has delivered a value into it, the type it keeps until it is given
    // another.
    private DbType? typeAsRun, typeAsDelivered;

    /// <summary>Has what the batch about to run leaves in the parameter wait for <see cref="DeliverOutput"/>.</summary>
    internal void HoldOutput()
    {
        if (this.Direction == ParameterDirection.Input || this.FromWire)
            return;
        this.holding = true;
        this.held = null;
        this.typeAsRun = null;
    }

    private void NoteTypeAsRun()
    {
        if (!this.HasDbType && this.typeAsRun is null && this.HeldValue is not null)
            this.typeAsRun = this.DbType;
    }

    /// <summary>
    /// Empties an output parameter whose batch has begun, as SqlClient does
    /// once it has sent the call: read before the batch is over, or after one
    /// that ends delivering nothing, it is null.
    /// </summary>
    internal void EmptyOutput()
    {
        if (!this.holding || this.Direction != ParameterDirection.Output)
            return;
        this.NoteTypeAsRun();
        var inProviderForm = this.InProviderForm;
        this.Value = null;
        this.InProviderForm = inProviderForm;
    }

    /// <summary>Whether the parameter was given, and so gives back, a <see cref="System.Data.SqlTypes"/> value.</summary>
    internal bool InProviderForm;

    /// <summary>Whether <paramref name="output"/> waits for <see cref="DeliverOutput"/>.</summary>
    internal bool HoldsBack(SqlValue output)
    {
        if (this.holding)
            this.held = output;
        return this.holding;
    }

    /// <summary>Gives the parameter the value that waited, if one did.</summary>
    internal void DeliverOutput()
    {
        var arrived = this.held;
        if (arrived is null)
            this.EmptyOutput();
        (this.holding, this.held) = (false, null);
        if (arrived is not { } output)
            return;
        this.NoteTypeAsRun();
        _ = ParameterBinding.WriteBack(this, output);
        // The type SqlClient takes from the value it keeps.
        this.typeAsDelivered = this.Direction == ParameterDirection.ReturnValue ? null : this.typeAsRun switch
        {
            DbType.Date => DbType.DateTime,
            DbType.Xml => DbType.String,
            DbType.Binary when this.InProviderForm => DbType.Object,
            var type => type,
        };
    }

    /// <summary>Forgets that a batch was to run: it was refused before it was sent, and leaves the parameter as it was.</summary>
    internal void KeepOutput() => (this.holding, this.held) = (false, null);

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
            this.GaveUpConverting = false;
            this.InProviderForm = value is System.Data.SqlTypes.INullable;
            this.typeAsDelivered = null;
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
    public override void ResetDbType() => (this.dbType, this.StaysMax) = (null, false);

    /// <summary>The parameter's name.</summary>
    public override string ToString() => this.ParameterName;

    /// <summary>A parameter like this one, in no collection, a value that can be copied (an array) copied with it as SqlClient does.</summary>
    internal SimulatedDbParameter Clone()
    {
        var clone = (SimulatedDbParameter)this.MemberwiseClone();
        clone.Owner = null;
        (clone.holding, clone.held, clone.Bound, clone.ReadValue, clone.OutputSqlValue, clone.SentTable) = (false, null, null, null, null, null);
        if (clone.value is ICloneable held)
            clone.value = held.Clone();
        return clone;
    }

    object ICloneable.Clone() => this.Clone();
}
