using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// A reference to a per-batch scalar variable (declared via <c>DECLARE</c>
/// or seeded from a SqlClient parameter). Captures the variable's name at
/// parse time and looks the slot up through <c>runtime.Batch</c> on each
/// <see cref="Run"/> call. The name-based lookup is what lets a cached
/// <see cref="Selection"/> replay under a fresh <see cref="BatchContext"/>
/// (the plan cache's reason to exist) — a slot reference captured at parse
/// time would bind to the parsing batch's <c>Variables</c> dict forever
/// and project the original parameter value on every replay. Intra-batch
/// <c>SET</c> / <c>SELECT @v = expr</c> mutations still surface because the
/// slot returned by the runtime lookup is the same one those statements
/// mutate. The parse-time <see cref="ParserContext.Batch"/>.GetVariableSlot
/// call still runs to validate the variable was declared (Msg 137 surfaces
/// at parse, not at first execution); the returned slot also feeds
/// <see cref="GetSqlType"/>, which only runs at parse time and so safely
/// captures parse-time <see cref="VariableSlot.DeclaredType"/>.
/// </summary>
internal sealed class VariableReference : Expression
{
    /// <summary>The name without its leading <c>@</c> — the Variables-dict key.</summary>
    public readonly string VariableName;

    /// <summary>The variable's declared type, as parsing found it.</summary>
    public readonly SqlType DeclaredType;

    public VariableReference(AtPrefixedString atPrefixed, ParserContext context)
    {
        // The token's value leaves out the leading '@', as the Variables-dict
        // key does; a second one (`@@x`) is part of the name.
        var raw = atPrefixed.Value;
        this.VariableName = raw;
        // Parse-time validation (and capture of the declared type for
        // GetSqlType) — this is what raises Msg 137 if @v was never declared.
        var slot = context.Batch.GetVariableSlot(raw);
        if (context.VariablesRefusedIn is { } statement)
            throw SimulatedSqlException.VariablesNotAllowed(statement);
        context.SimpleParameterizationBlocked = true;
        context.NoteVariableRead(raw);
        this.declarationSnapshot = context.Batch.DeclarationSnapshotOf(this.VariableName, slot);
        this.DeclaredType = slot.DeclaredType;
        this.spelledNumeric = slot.SpelledNumeric;
        this.aliasType = slot.AliasType;
        this.xmlTyping = new XmlTyping(slot.XmlSchemaCollection, slot.XmlDocument);
        this.Mask = slot.Mask;
        // A CLR-typed value opens the statement's transaction (probed
        // 2026-09-28 against SQL Server 2025).
        if (this.DeclaredType is HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType)
            context.Batch.CurrentStatement.MarkOpensTransaction();
    }

    /// <summary>
    /// The variable's <see cref="VariableSlot.Mask"/> where this reference was
    /// parsed, which is the taint a scalar UDF body's analysis walk carries
    /// from assignment to use.
    /// </summary>
    internal readonly DataMask? Mask;

    private readonly bool spelledNumeric;

    /// <summary>
    /// In a cursor's query, the variable's value as the <c>DECLARE</c> found
    /// it, which the cursor reads in place of the live one; null elsewhere.
    /// </summary>
    private readonly VariableSlot? declarationSnapshot;

    internal override bool ResultReportsNumeric => this.spelledNumeric;

    private readonly Schemas.AliasType? aliasType;

    internal override Schemas.AliasType? ResultAliasType => this.aliasType;

    private readonly XmlTyping xmlTyping;

    internal override XmlTyping ResultXmlTyping => this.xmlTyping;

    internal override bool ParallelSafe => true;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var slot = this.declarationSnapshot ?? runtime.Batch.Variables[this.VariableName];
        // Asked first, since a filter reads its variables for every row.
        return runtime.Batch.CurrentStatement is { HasAssigned: true } statement && !runtime.RunningVariables && statement.StartValueOf(slot) is { } began ? began : slot.Value;
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => this.DeclaredType;

    internal override string DebugDisplay() => $"@{this.VariableName}";

    internal override void Describe(NodeShape shape) => shape.Local(this.VariableName);

    internal override bool IsRowIndependent => true;
}
