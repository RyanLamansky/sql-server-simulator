using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Represents a <c>@v = expr</c> projection element in a SELECT-assign:
/// holds the variable's name and declared type and the RHS source
/// expression. <c>Run</c> has the side effect of writing to the executing
/// batch's slot for the variable (mutated as the projection runs row-by-row)
/// via the standard CAST coercion path; the returned <see cref="SqlValue"/>
/// is the post-coerce value but is never surfaced because SELECT-assign
/// produces no result rows. The slot is looked up as each row assigns it,
/// as <see cref="VariableReference"/> reads it, so a cached plan assigns the
/// variables of the batch replaying it.
/// </summary>
/// <remarks>
/// Empty-result-keeps-prior-value (probe-confirmed) falls out naturally:
/// when the FROM clause yields zero rows, this expression's <c>Run</c>
/// is never called, so the slot retains its prior value. Non-empty
/// last-row-wins (also probe-confirmed) follows from per-row evaluation
/// — each row's <c>Run</c> overwrites the slot, so the final value is the
/// last iterated row's RHS.
/// </remarks>
internal sealed class AssignmentExpression(string variableName, VariableSlot slot, Expression source) : Expression
{
    /// <summary>The variable's name as written, which the executing batch's <see cref="BatchContext.GetVariableSlot"/> finds it by.</summary>
    public readonly string VariableName = variableName;

    /// <summary>The variable's declared type, as parsing found it.</summary>
    public readonly SqlType DeclaredType = slot.DeclaredType;

    public readonly int? DeclaredMaxLength = slot.DeclaredMaxLength;

    public readonly Expression Source = source;

    /// <summary>
    /// The mask the assigned value reads through, set with the projection's
    /// <see cref="Selection.ColumnMasks"/>; see <see cref="DataMasking.ForAssignment(BatchContext, DataMask, SqlValue, SqlValue, SqlType)"/>.
    /// </summary>
    internal DataMask? Mask;

    /// <summary>
    /// The value as an append to the variable's text in place, when it is one;
    /// nothing reads what <see cref="Run"/> then returns.
    /// </summary>
    private readonly StringAppend? append = StringAppend.Of(variableName, slot, source);

    /// <summary>Set for one assigned once every row is in (<see cref="Selection.AssignedAtEnd"/>), which a row only computes.</summary>
    internal bool OnlyComputes;

    /// <summary>Set for one assigned as its row is, among others that are, though computed ahead of the sort with the variables as the statement found them.</summary>
    internal bool ComputedAhead;

    /// <summary>The variable whose value is copied as it stands, <c>@b = @a</c>, which real reads as it assigns rather than ahead of a sort; null for any other value.</summary>
    internal string? Copies
    {
        get
        {
            var value = this.Source;
            while (value is Parenthesized parenthesized)
                value = parenthesized.Wrapped;
            return (value as VariableReference)?.VariableName;
        }
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var slot = runtime.Batch.GetVariableSlot(this.VariableName);
        var onlyComputes = this.OnlyComputes || runtime.Batch.CurrentStatement.AssignsAtEnd;
        if (!onlyComputes)
        {
            runtime.Batch.CurrentStatement.NoteAssigning(slot);
            if (!this.ComputedAhead)
                runtime = new(runtime.ResolveColumn, runtime.Batch, runningVariables: true);
        }
        // An append returns a NULL in the value's stead rather than build the
        // string it grew, which no reader of the rows asks for.
        if (!onlyComputes && !this.ComputedAhead && this.append is { } append && append.TryAppend(slot, runtime))
            return SqlValue.Null(this.DeclaredType);
        var value = this.Source.Run(runtime);
        Cast.RejectRoundingUnderRoundAbort(value, this.DeclaredType, runtime.Batch);
        var coerced = SqlValue.NameVariantBase(value, Assigned(value, this.DeclaredType, this.DeclaredMaxLength, runtime.Batch), this.Source.ResultReportsNumeric);
        if (this.Mask is { } mask)
            coerced = DataMasking.ForAssignment(runtime.Batch, mask, value, coerced, this.DeclaredType);
        if (!onlyComputes)
            slot.Assign(coerced);
        return coerced;
    }

    /// <summary>
    /// <paramref name="value"/> as a variable of <paramref name="type"/> takes
    /// it: NULL for one that overflows it, where the session answers that so
    /// (<see cref="BatchContext.AbsorbsArithmeticFault"/>, probed 2026-12-29
    /// against SQL Server 2025).
    /// </summary>
    internal static SqlValue Assigned(SqlValue value, SqlType type, int? maxLength, BatchContext batch)
    {
        try
        {
            return Cast.ApplyCoercion(value, type, maxLength);
        }
        catch (SimulatedSqlException overflow) when (batch.AbsorbsArithmeticFault(overflow))
        {
            return Cast.AbsorbedOverflow(type);
        }
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // The slot's type is the projection's, but the source still has to bind
        // — that is what surfaces the assigned expression's own compile-time
        // errors, including a varchar whose collation never resolved (Msg 456;
        // an nvarchar one settles against the slot silently).
        var sourceType = this.Source.GetSqlType(batch, resolveColumnType);
        UnresolvedCollation.RequireAssignable(sourceType);
        EncryptionDeduction.NoteAssigned(this.VariableName, slot: null, this.DeclaredType, this.Source, sourceType);
        AssignmentRules.RequireAssignable(this.Source, sourceType, this.DeclaredType);
        return this.DeclaredType;
    }

    internal override string DebugDisplay() => $"@{this.DeclaredType} = {this.Source.DebugDisplay()}";

    internal override void Describe(NodeShape shape) => shape.Local(this.VariableName).Child(this.Source);
}
