namespace SqlServerSimulator.Parser;

/// <summary>
/// Whose default, check or computed column is being parsed, which decides the
/// functions it may call (probed 2026-12-31 against SQL Server 2025).
/// </summary>
internal enum DeclaringTable : byte
{
    /// <summary>None: the expression stands in a statement of its own.</summary>
    None,

    /// <summary>A table's, whose functions are its own database's: tempdb's for a temporary table.</summary>
    Table,

    /// <summary>A table variable's, a table type's or a function's return table's, or a <c>CREATE DEFAULT</c>'s, which call no function of a user's and no method of a CLR type.</summary>
    Variable,
}
