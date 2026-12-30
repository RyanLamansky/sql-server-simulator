using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// One user-defined stored procedure. Created via <c>CREATE [OR ALTER]
/// PROCEDURE schema.name [(@p type [=default] [OUTPUT], ...)] [WITH options]
/// AS [body]</c>, dropped via <c>DROP PROCEDURE</c>, invoked via
/// <c>EXEC schema.name ...</c> or <see cref="System.Data.CommandType.StoredProcedure"/>.
/// Lives in its owning <see cref="Schema"/>'s <see cref="Schema.Procedures"/>
/// dict; the name namespace is shared with tables / views / functions
/// (Msg 2714 on collision).
/// </summary>
/// <remarks>
/// <para>
/// Body source is captured at CREATE time between the <c>AS</c> keyword
/// (exclusive) and end-of-batch (or the trailing statement boundary), then
/// re-tokenized per call inside a fresh child <see cref="BatchContext"/>.
/// Unlike scalar UDFs, BEGIN/END is optional — real SQL Server accepts
/// <c>CREATE PROCEDURE p AS SELECT 1</c> and the multi-statement form
/// without an outer block (probe-confirmed against SQL Server 2025).
/// </para>
/// <para>
/// Per-call execution allocates a child <see cref="BatchContext"/> via the
/// procedure-body constructor: parameters pre-seed <c>Variables</c>; a
/// <see cref="ProcFrame"/> gates value-form <c>RETURN N</c> and
/// captures the return code; result sets from <c>SELECT</c> statements in
/// the body propagate to the outer caller's iterator (distinct from scalar
/// UDF bodies, which discard).
/// </para>
/// </remarks>
internal sealed class Procedure(
    Schema schema,
    string name,
    int objectId,
    ProcedureParameter[] parameters,
    string bodyText,
    DateTime createDate,
    int bodyLineOffset = 0)
    : SchemaObject(name, objectId, schema.SchemaId, createDate)
{
    public Schema Schema = schema;

    /// <summary>
    /// The database a temporary procedure's <c>CREATE</c> name qualified with
    /// but tempdb ignored, which its body compile names in a fresh Msg 2701
    /// (probed 2026-10-21 against SQL Server 2025); null when none.
    /// </summary>
    public string? IgnoredDatabaseInName;

    /// <summary>
    /// Number of newlines in the <c>CREATE</c> text that precede
    /// <see cref="BodyText"/>'s start. Added to a body error's line so the
    /// reported number is relative to the whole <c>CREATE PROCEDURE</c>
    /// statement rather than the stored body span, matching real SQL Server
    /// (probe-confirmed). Threaded onto the per-call child batch's
    /// <see cref="BatchContext.LineOffset"/>.
    /// </summary>
    public readonly int BodyLineOffset = bodyLineOffset;

    public override string ObjectTypeCode => this.ClrEntry is null ? "P " : "PC";
    public override string ObjectTypeDescription => this.ClrEntry is null ? "SQL_STORED_PROCEDURE" : "CLR_STORED_PROCEDURE";

    /// <summary>
    /// The scalar function this is the procedure form of, which is how
    /// <c>EXEC</c> runs it (<see cref="ScalarFunction.ProcedureForm"/>); null
    /// for a procedure.
    /// </summary>
    public ScalarFunction? Function;

    /// <summary>The object its locks, permissions, owner and plans belong to: itself, or the function it is the form of.</summary>
    public SchemaObject Module => this.Function is { } function ? function : this;

    /// <summary>
    /// The bound method of a CLR procedure (<c>AS EXTERNAL NAME</c>), which
    /// runs in place of a body; <see langword="null"/> for a T-SQL procedure.
    /// A CLR procedure's <see cref="BodyText"/> is empty and it has no
    /// <c>sys.sql_modules</c> row.
    /// </summary>
    public ClrEntryPoint? ClrEntry;

    /// <summary>
    /// Whether the procedure was created <c>WITH RECOMPILE</c>, which compiles
    /// its body afresh on every call and keeps no <see cref="CompiledPlan"/>.
    /// </summary>
    public bool RecompilesEveryCall;

    /// <summary>The plan the body compiled to on its last uncached call, while it stands.</summary>
    public ModulePlan? CompiledPlan;

    /// <summary>
    /// Declared parameters in source order. Each carries name, type, optional
    /// default expression, and an <c>IsOutput</c> flag for <c>OUTPUT</c> /
    /// <c>OUT</c>-declared params (which writeback to the caller's argument
    /// variable at proc exit).
    /// </summary>
    public readonly ProcedureParameter[] Parameters = parameters;

    /// <summary>
    /// Raw source text of the body — everything between the <c>AS</c> keyword
    /// (exclusive) and the trailing statement boundary that terminated the
    /// CREATE/ALTER PROCEDURE statement. Re-tokenized and re-parsed per call.
    /// Empty bodies are legal (probe-confirmed: <c>CREATE PROC p AS</c> with
    /// nothing after <c>AS</c> succeeds and yields one empty result set when
    /// invoked).
    /// </summary>
    public readonly string BodyText = bodyText;

    /// <summary>
    /// The module's <c>WITH EXECUTE AS</c> clause captured at CREATE:
    /// <c>OWNER</c> / <c>SELF</c> / <c>CALLER</c> or a database-user name;
    /// <c>null</c> when the clause is absent. Pushed as an impersonation frame
    /// around the body at invocation (OWNER / SELF resolve to dbo, CALLER is a
    /// no-op).
    /// </summary>
    public string? ExecuteAsClause;

    /// <summary>
    /// The procedure's number in its group — 1 for the procedure the schema
    /// holds, 2 to 32767 for a numbered procedure (<c>CREATE PROCEDURE p;2</c>),
    /// which shares the group's name and object id and runs as
    /// <c>EXEC p;2</c>.
    /// </summary>
    public short GroupNumber = 1;

    /// <summary>
    /// The group's numbered procedures by number, on its number-1 procedure;
    /// null while it has none. <c>ALTER PROCEDURE p</c> carries them onto the
    /// replacement and <c>DROP PROCEDURE p</c> drops them with it.
    /// </summary>
    public SortedDictionary<short, Procedure>? Numbered;

    /// <summary>
    /// Whether <c>sp_procoption</c> marked the procedure to run at startup,
    /// which <c>OBJECTPROPERTY(…, 'ExecIsStartup')</c> and
    /// <c>sys.procedures.is_auto_executed</c> report and an <c>ALTER
    /// PROCEDURE</c> keeps.
    /// </summary>
    public bool IsStartup;

    /// <summary>
    /// For a temporary procedure (<c>#p</c> or <c>##p</c>), which lives in
    /// <c>tempdb</c>'s <c>dbo</c> under its name there (a local one's written
    /// name padded and suffixed, <see cref="SimulatedDbConnection.TemporaryProcedureName"/>),
    /// the database that was current when it was created: its body binds and
    /// runs there, while <c>DB_NAME()</c> and its dynamic SQL see the caller's
    /// (probed 2026-10-16 against SQL Server 2025). Null for any other procedure.
    /// </summary>
    public Database? TemporaryBindingDatabase;

    /// <summary>
    /// The session that created a temporary procedure, whose end drops it — a
    /// global one's too, whoever else is running it, though a call already
    /// running finishes (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    public SessionToken? OwnerSession;
}

/// <summary>
/// One declared parameter on a <see cref="Procedure"/>. The <see cref="Name"/>
/// is stored with the leading <c>@</c> stripped (matching the
/// <see cref="BatchContext.Variables"/> keying convention).
/// </summary>
internal sealed class ProcedureParameter(string name, SqlType type, int? declaredMaxLength, Expression? defaultExpression, bool isOutput, TableType? tableType = null, bool isCursor = false)
{
    public readonly string Name = name;
    /// <summary>The declared type, a string one in the database's collation; not readonly for <c>ALTER DATABASE … COLLATE</c>, which it follows.</summary>
    public SqlType Type = type;

    /// <summary>Declared <c>numeric</c> rather than <c>decimal</c>; see <see cref="HeapColumn.SpelledNumeric"/>.</summary>
    public bool SpelledNumeric;

    /// <summary>The user alias type the parameter was declared with; see <see cref="HeapColumn.AliasType"/>.</summary>
    public AliasType? AliasType;

    /// <summary>The collection an <c>xml(…)</c> parameter is typed by; see <see cref="HeapColumn.XmlSchemaCollection"/>.</summary>
    public XmlSchemaCollection? XmlSchemaCollection;

    /// <summary>The parameter was declared <c>xml(DOCUMENT …)</c>; see <see cref="HeapColumn.XmlDocument"/>.</summary>
    public bool XmlDocument;

    /// <summary>
    /// True when the parameter is a cursor parameter (<c>@c CURSOR VARYING
    /// OUTPUT</c>). Cursor parameters are output-only (real SQL Server requires
    /// <c>VARYING OUTPUT</c>): the body <c>SET</c>s and <c>OPEN</c>s a cursor
    /// on the parameter, and the invocation binds it back into the caller's
    /// cursor variable. The <see cref="Type"/> placeholder is unused for these.
    /// </summary>
    public readonly bool IsCursor = isCursor;

    /// <summary>
    /// Non-null when this parameter is a table-valued parameter — references
    /// the <see cref="TableType"/> that defines its column shape. Always
    /// implies <see cref="IsOutput"/> is false and <c>READONLY</c> was set
    /// at CREATE PROCEDURE time (Msg 352 otherwise — probed). The
    /// <see cref="Type"/> field for TVP parameters is the placeholder
    /// <see cref="SqlType.Int32"/> (catalog views consult
    /// <see cref="TableType"/> instead — system_type_id 243 for TVP rows in
    /// sys.parameters / sys.types).
    /// </summary>
    public readonly TableType? TableType = tableType;

    /// <summary>
    /// The declared <c>(N)</c> on a variable-length string/binary type, kept
    /// alongside <see cref="Type"/> for catalog-view fidelity
    /// (<c>INFORMATION_SCHEMA.PARAMETERS.CHARACTER_MAXIMUM_LENGTH</c>).
    /// Null when not applicable.
    /// </summary>
    public readonly int? DeclaredMaxLength = declaredMaxLength;

    /// <summary>
    /// The <c>= expr</c> default, parsed once at CREATE PROCEDURE time and
    /// evaluated in the per-call <see cref="BatchContext"/> when the caller
    /// omits the argument or passes the <c>DEFAULT</c> keyword.
    /// <see langword="null"/> when no default was declared — calls must
    /// supply the argument or raise Msg 201 (probe-confirmed).
    /// </summary>
    public readonly Expression? Default = defaultExpression;

    /// <summary>
    /// True when the parameter was declared with <c>OUTPUT</c> or <c>OUT</c>.
    /// Surfaces in <c>sys.parameters.is_output</c> and gates EXEC-time
    /// writeback to the caller's argument variable: only OUTPUT-declared
    /// params, AND only when the caller passed <c>OUTPUT</c> on the
    /// corresponding argument, write back at proc exit. Probe-confirmed: a
    /// caller that omits <c>OUTPUT</c> on an OUTPUT-declared param silently
    /// suppresses the writeback (the caller's variable retains its
    /// pre-EXEC value).
    /// </summary>
    public readonly bool IsOutput = isOutput;
}
