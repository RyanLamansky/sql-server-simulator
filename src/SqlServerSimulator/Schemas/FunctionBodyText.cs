namespace SqlServerSimulator.Schemas;

/// <summary>
/// What a scalar function's body holds by its own text, which decides whether
/// a statement calling it may read data (<see cref="SchemaBinding.MayReadData(ScalarFunction)"/>).
/// </summary>
/// <param name="reads">Whether it reads, or may: a <c>SELECT</c>, an <c>EXEC</c>, or a name in another database.</param>
/// <param name="declares">Whether it declares a variable.</param>
/// <param name="names">The two-part names it holds, whose functions may read; empty when it reads by itself.</param>
internal sealed class FunctionBodyText(bool reads, bool declares, (string Qualifier, string Leaf)[] names)
{
    public readonly bool Reads = reads;

    public readonly bool Declares = declares;

    public readonly (string Qualifier, string Leaf)[] Names = names;
}
