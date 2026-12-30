using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// A math function whose overflow, divide by zero or invalid operation the
/// session may answer with NULL (<see cref="BatchContext.AbsorbsArithmeticFault"/>,
/// probed 2026-12-29 against SQL Server 2025 for each of them).
/// </summary>
internal abstract class MathFunction : Expression
{
    public sealed override SqlValue Run(RuntimeContext runtime)
    {
        SqlType resultType = SqlType.Float;
        try
        {
            return this.Compute(runtime, ref resultType);
        }
        catch (SimulatedSqlException fault) when (runtime.Batch.AbsorbsArithmeticFault(fault))
        {
            return SqlValue.Null(resultType);
        }
    }

    /// <summary>
    /// The function's value. <paramref name="resultType"/>, <c>float</c> as it
    /// comes, is set ahead of anything that can fail where the result's type
    /// is another.
    /// </summary>
    protected abstract SqlValue Compute(RuntimeContext runtime, ref SqlType resultType);
}
