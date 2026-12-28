using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Active-scalar-UDF-call state on a <see cref="BatchContext"/>. The
/// presence of a non-null <see cref="BatchContext.UdfFrame"/> tells the
/// dispatch loop that the batch is executing a function body — relaxes the
/// <c>RETURN &lt;expr&gt;</c> rejection (Msg 178) and provides the slot the
/// body writes its return value into.
/// </summary>
internal sealed class UdfFrame(SqlType returnType)
{
    /// <summary>Declared return type, used to coerce <see cref="ReturnedValue"/> on assignment.</summary>
    public readonly SqlType ReturnType = returnType;

    /// <summary>
    /// The value the body's last <c>RETURN &lt;expr&gt;</c> assigned, or
    /// <see cref="SqlValue.Null"/> of <see cref="ReturnType"/> if dispatch
    /// completed without one. The call site reads this after the body's
    /// dispatch returns.
    /// </summary>
    public SqlValue ReturnedValue = SqlValue.Null(returnType);

    /// <summary>
    /// Set on the frame of the walk that settles which masked columns the
    /// function's result reads (<see cref="Schemas.ScalarFunction.ReturnMask"/>):
    /// the body's variable assignments record what they read on their slots
    /// and each <c>RETURN</c> adds its value's to <see cref="ReturnMask"/>.
    /// </summary>
    public bool AnalyzesReturnMask;

    /// <summary>
    /// How many <c>IF</c>s and <c>WHILE</c>s the analysis walk is inside,
    /// where an assignment may not happen and so leaves what the variable
    /// held before it standing beside what it brings.
    /// </summary>
    public int ConditionalDepth;

    /// <summary>What a variable holding <paramref name="held"/> reads once assigned what reads <paramref name="read"/>, for the analysis walk.</summary>
    public DataMask? AfterAssignment(DataMask? held, DataMask? read) => this.ConditionalDepth == 0 ? read : DataMask.Merge(held, read);

    /// <summary>What the analysis walk's <c>RETURN</c>s read, merged; see <see cref="AnalyzesReturnMask"/>.</summary>
    public DataMask? ReturnMask;

    /// <summary>
    /// The function a call runs the body of, whose values and conditions its
    /// parse keeps for the next call (<see cref="Schemas.ScalarFunction.BodyExpressions"/>);
    /// null for a walk of the body that isn't a call.
    /// </summary>
    public Schemas.ScalarFunction? Function;
}
