using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class SimulatedSqlException
{
    /// <summary>
    /// Mimics SQL Server error 9826: <c>DECOMPRESS</c> was handed bytes that
    /// aren't a gzip stream, or one whose trailer disagrees with its contents
    /// (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CorruptedDataForDecompress() =>
        new("Uncompressed or corrupted data passed as argument to DECOMPRESS builtin.", 9826, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4115 — a TOP / OFFSET / FETCH count reading the
    /// query's own column, a subquery's reference or aggregate over one
    /// included. The message names the column's leaf however it was qualified
    /// (probed 2026-09-28 against SQL Server 2025: <c>TOP (t.a)</c> reports
    /// <c>"a"</c>).
    /// </summary>
    internal static SimulatedSqlException ColumnReferenceNotAllowed(MultiPartName name)
        => new($"The reference to column \"{name.Leaf}\" is not allowed in an argument to a TOP, OFFSET, or FETCH clause. Only references to columns at an outer scope or standalone expressions and subqueries are allowed here.", 4115, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 205 — fired when the branches of a UNION /
    /// INTERSECT / EXCEPT chain have different column counts.
    /// </summary>
    internal static SimulatedSqlException SetOpUnequalColumnCount() =>
        new("All queries combined using a UNION, INTERSECT or EXCEPT operator must have an equal number of expressions in their target lists.", 205, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 116 — fired when an IN(SELECT) subquery
    /// projects more than one column. EXISTS doesn't trip this; only
    /// constructs that need a single value per row do.
    /// </summary>
    internal static SimulatedSqlException SubqueryNotIntroducedWithExists() =>
        new("Only one expression can be specified in the select list when the subquery is not introduced with EXISTS.", 116, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 130 — an aggregate whose argument expression
    /// contains another aggregate or a subquery at any depth
    /// (<c>SUM(MAX(a))</c>, <c>MAX(CASE WHEN EXISTS(…) THEN a END)</c>).
    /// A <em>windowed</em> aggregate over an aggregate is legal and must not
    /// reach this (<c>SUM(SUM(b)) OVER ()</c> returns a value on real).
    /// Class 15 — a bind-time error, unlike the class-16 Msg 8120 family.
    /// </summary>
    internal static SimulatedSqlException AggregateOnAggregateOrSubquery() =>
        new("Cannot perform an aggregate function on an expression containing an aggregate or a subquery.", 130, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 1028: <c>GROUP BY ALL</c> with a <c>ROLLUP</c>,
    /// <c>CUBE</c> or <c>GROUPING SETS</c> item, a legacy <c>WITH ROLLUP</c> /
    /// <c>WITH CUBE</c>, or an empty grouping set beside another item. A
    /// parse-phase error that ends the batch's parse where it is raised
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException GroupingSetsInGroupByAll() =>
        new("The CUBE, ROLLUP, and GROUPING SETS constructs are not allowed in a GROUP BY ALL clause.", 1028, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8710: an aggregate with no mergeable partial
    /// state — <c>STRING_AGG</c>, <c>CHECKSUM_AGG</c> — in a query whose ROLLUP
    /// / CUBE / GROUPING SETS expand to more than one grouping set.
    /// </summary>
    internal static SimulatedSqlException SubaggregatesNotMergeable() =>
        new("Aggregate functions that are used with CUBE, ROLLUP, or GROUPING SET queries must provide for the merging of subaggregates. To fix this problem, remove the aggregate function or write the query using UNION ALL over GROUP BY clauses.", 8710, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8711: two aggregates of one query, each with a
    /// <c>WITHIN GROUP</c> order, that no one order of its rows serves.
    /// </summary>
    internal static SimulatedSqlException IncompatibleAggregateOrders() =>
        new("Multiple ordered aggregate functions in the same scope have mutually incompatible orderings.", 8711, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server's Msg 324 — <c>INTERSECT ALL</c> (state 1) or
    /// <c>EXCEPT ALL</c> (state 2), which real parses and refuses (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SetOperatorAllNotSupported(string operatorName, byte state) =>
        new($"The 'ALL' version of the {operatorName} operator is not supported.", 324, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 10703: a GROUP BY whose ROLLUP / CUBE /
    /// GROUPING SETS items expand to more than 4096 grouping sets once
    /// combined — <c>CUBE</c> over twelve columns is the largest that passes
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TooManyGroupingSets() =>
        new("Too many grouping sets. The maximum number is 4096.", 10703, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 557: a function body's <c>EXEC</c> reaching a
    /// procedure, raised as the statement runs — the <c>CREATE</c> accepted it
    /// (probed 2026-10-04 against SQL Server 2025) — and ending the batch and
    /// its transaction (probed 2026-12-30).
    /// </summary>
    internal static SimulatedSqlException OnlyFunctionsExecutableFromFunction() =>
        new("Only functions and some extended stored procedures can be executed from within a function.", 557, 16, 2) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server's Msg 1054: a construct a schema-bound module's body
    /// may not hold, raised by the parser standing on it — <c>GROUP BY ALL</c>'s
    /// <c>ALL</c> is state 8, a select-list <c>*</c> state 6 and a qualified
    /// <c>t.*</c> state 7, or 1 and 2 in a statement's own query within a
    /// function's statement list (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SyntaxNotAllowedInSchemaBoundObject(string syntax, byte state) =>
        new($"Syntax '{syntax}' is not allowed in schema-bound objects.", 1054, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 7417: <c>GROUP BY ALL</c> over a <c>WHERE</c>
    /// in a query whose own <c>FROM</c> reads a linked server's table or an
    /// <c>OPENQUERY</c> rowset. A binding error, raised as the batch compiles
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException GroupByAllOverRemoteSource() =>
        new("GROUP BY ALL is not supported in queries that access remote tables if there is also a WHERE clause in the query.", 7417, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 144 — an aggregate or subquery appears in a
    /// GROUP BY list expression (<c>GROUP BY MAX(a)</c>,
    /// <c>GROUP BY (SELECT …)</c>). Takes precedence over
    /// <see cref="GroupByExpressionHasNoLocalColumn"/>: a correlated subquery
    /// grouping item reports this even though it does reference a local column.
    /// </summary>
    internal static SimulatedSqlException AggregateOrSubqueryInGroupBy() =>
        new("Cannot use an aggregate or a subquery in an expression used for the group by list of a GROUP BY clause.", 144, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 164 — a GROUP BY item that references no column
    /// of the current query's own sources (<c>GROUP BY 1</c>,
    /// <c>GROUP BY GETDATE()</c>, <c>GROUP BY @v</c>, or an item naming only an
    /// outer reference). The rule is purely about column presence, not
    /// determinism: <c>GROUP BY a + DATEPART(year, GETDATE())</c> is legal
    /// because it contains <c>a</c>. Checked per item, so one offending
    /// expression fails the statement even beside a valid one.
    /// </summary>
    internal static SimulatedSqlException GroupByExpressionHasNoLocalColumn() =>
        new("Each GROUP BY expression must contain at least one column that is not an outer reference.", 164, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8120 — a column in the SELECT list of an
    /// aggregate query (any aggregate, GROUP BY, or HAVING is present) that is
    /// neither inside an aggregate nor a GROUP BY item. The name is
    /// source-qualified (<c>t.b</c>), matching the two-part <c>%.*ls.%.*ls</c>
    /// template. SQL Server is strict here — no functional-dependency
    /// relaxation — and binds it at parse time, before any row is read.
    /// </summary>
    internal static SimulatedSqlException ColumnNotInGroupByForSelect(string qualifiedColumn) =>
        new($"Column '{qualifiedColumn}' is invalid in the select list because it is not contained in either an aggregate function or the GROUP BY clause.", 8120, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8121 — the HAVING-clause counterpart to
    /// <see cref="ColumnNotInGroupByForSelect"/>.
    /// </summary>
    internal static SimulatedSqlException ColumnNotInGroupByForHaving(string qualifiedColumn) =>
        new($"Column '{qualifiedColumn}' is invalid in the HAVING clause because it is not contained in either an aggregate function or the GROUP BY clause.", 8121, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8127 — the ORDER BY counterpart to
    /// <see cref="ColumnNotInGroupByForSelect"/>. This message double-quotes the
    /// column name where the SELECT / HAVING forms single-quote it.
    /// </summary>
    internal static SimulatedSqlException ColumnNotInGroupByForOrderBy(string qualifiedColumn) =>
        new($"Column \"{qualifiedColumn}\" is invalid in the ORDER BY clause because it is not contained in either an aggregate function or the GROUP BY clause.", 8127, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8161 — raised when an argument to
    /// <c>GROUPING()</c> or <c>GROUPING_ID()</c> doesn't match any
    /// expression in the surrounding query's GROUP BY clause (or when the
    /// function is used outside a GROUP BY context entirely). The function
    /// name appears verbatim in the message (probe-confirmed: <c>GROUPING</c>
    /// uses uppercase, <c>GROUPING_ID</c> uses the underscored form).
    /// </summary>
    internal static SimulatedSqlException GroupingArgumentNotInGroupBy(int argumentIndex, string functionName = "GROUPING") =>
        new($"Argument {argumentIndex} of the {functionName} function does not match any of the expressions in the GROUP BY clause.", 8161, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8156 — the same output column name given twice
    /// for one table source. Raised by a PIVOT whose <c>IN</c> list repeats a
    /// value (each becomes an output column) and by a derived table whose
    /// column-alias list repeats a name. <paramref name="alias"/> is the alias
    /// given to that source.
    /// </summary>
    internal static SimulatedSqlException ColumnSpecifiedMultipleTimes(string column, string alias) =>
        new($"The column '{column}' was specified multiple times for '{alias}'.", 8156, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8167 — raised when the columns in an
    /// UNPIVOT's <c>IN</c> list don't all share one type (UNPIVOT folds them
    /// into a single value column, so their types must match). The
    /// conflicting column name is double-quoted in the message.
    /// </summary>
    internal static SimulatedSqlException UnpivotColumnTypeConflict(string column) =>
        new($"The type of column \"{column}\" conflicts with the type of other columns specified in the UNPIVOT list.", 8167, 16, 1);

    /// <summary>
    /// Msg 277: an <c>UNPIVOT</c> list naming one column twice, in any spelling
    /// the column's name answers to; the message names the first (probed
    /// 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UnpivotColumnRepeated(string column) =>
        new($"The column \"{column}\" is specified multiple times in the column list of the UNPIVOT operator.", 277, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 512 — fired when a scalar subquery (or one
    /// behind a comparison operator) returns more than one row. Verbatim
    /// text from the probed real SQL Server, including the literal extra
    /// space in the <c>&lt;= , &gt;</c> sequence.
    /// </summary>
    internal static SimulatedSqlException SubqueryReturnedMoreThanOneValue() =>
        new("Subquery returned more than 1 value. This is not permitted when the subquery follows =, !=, <, <= , >, >= or when the subquery is used as an expression.", 512, 16, 1);

    /// <summary>
    /// Mimics the SqlException that occurs then when a TOP or FETCH clause returns something other than an integer.
    /// </summary>
    /// <returns>The exception.</returns>
    internal static SimulatedSqlException TopFetchRequiresInteger() => new("The number of rows provided for a TOP or FETCH clauses row count parameter must be an integer.", 1060, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 127 — a <c>TOP (n)</c> / <c>FETCH</c> row-count
    /// value resolved to a negative number. A written negative <c>FETCH</c>
    /// count is Msg 10744 instead. Wording verbatim.
    /// </summary>
    internal static SimulatedSqlException TopRowCountMustNotBeNegative() =>
        new("A TOP N or FETCH rowcount value may not be negative.", 127, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 1031 — a <c>TOP (n) PERCENT</c> or an
    /// <c>UPDATE STATISTICS … SAMPLE n PERCENT</c> value fell outside the 0–100
    /// range. Wording verbatim.
    /// </summary>
    /// <param name="written">Whether the percentage is written in the text rather than read as the statement runs.</param>
    internal static SimulatedSqlException TopPercentOutOfRange(bool written = true) =>
        new("Percent values must be between 0 and 100.", 1031, 15, 1) { RaisedReadingCount = !written };

    /// <summary>
    /// Mimics SQL Server's Msg 1014 — a <c>TOP</c> / <c>FETCH</c> clause
    /// resolved to an invalid value (NULL for the <c>PERCENT</c> form).
    /// Wording verbatim.
    /// </summary>
    internal static SimulatedSqlException TopClauseInvalidValue() =>
        new("A TOP or FETCH clause contains an invalid value.", 1014, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10743 — an <c>OFFSET</c> count that isn't an
    /// integer, NULL included (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OffsetRequiresInteger() =>
        new("The number of rows provided for a OFFSET clause must be an integer.", 10743, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 1062 — <c>TOP N WITH TIES</c> used without a
    /// corresponding ORDER BY clause. Wording verbatim.
    /// </summary>
    internal static SimulatedSqlException TopWithTiesRequiresOrderBy() =>
        new("The TOP N WITH TIES clause is not allowed without a corresponding ORDER BY clause.", 1062, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5362 — an <c>OVER w</c> reference or a
    /// <c>WINDOW</c> definition named a window with no matching
    /// <c>WINDOW w AS (…)</c> definition. Wording verbatim (SQL Server 2022+),
    /// Level 15; State 3 when the query block has no WINDOW clause, 4 when an
    /// OVER names none of its windows, 7 when a definition does.
    /// </summary>
    internal static SimulatedSqlException WindowIsUndefined(string windowName, byte state) =>
        new($"Window '{windowName}' is undefined.", 5362, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 4123 — an <c>OVER (w …)</c> refinement supplied
    /// an element (<c>PARTITION BY</c> / <c>ORDER BY</c> / frame) the named
    /// window it refines already carries. Wording verbatim, including the
    /// two-word "can not". Class 15, and the state tracks the windowed
    /// function rather than the conflicting element or either window — State
    /// 3 for a ranking function (<c>ROW_NUMBER</c>, <c>RANK</c>,
    /// <c>DENSE_RANK</c>, <c>NTILE</c>) and the <c>PERCENT_RANK</c> /
    /// <c>CUME_DIST</c> pair, State 2 for every other (probed 2026-10-26
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException WindowElementAlreadySpecified(bool ranking) =>
        new("Window element in OVER clause can not also be specified in WINDOW clause.", 4123, 15, ranking ? (byte)3 : (byte)2);

    /// <summary>
    /// Mimics SQL Server's Msg 4106 — a frame-rejecting window function
    /// referenced a named window that carries a frame. Distinct from
    /// <see cref="FunctionMayNotHaveWindowFrame"/> (Msg 10752, the inline
    /// <c>OVER (… ROWS …)</c> and <c>OVER (w ROWS …)</c> refinement form)
    /// despite the identical wording. Probe-confirmed against SQL Server 2025
    /// (2026-08-01): Class 15, State 2 for the ranking / distribution family
    /// and State 1 for <c>lag</c> / <c>lead</c> / the percentile pair.
    /// </summary>
    internal static SimulatedSqlException NamedWindowMayNotHaveWindowFrame(string functionLowerName, bool isRankingFamily) =>
        new($"The function '{functionLowerName}' may not have a window frame.", 4106, 15, isRankingFamily ? (byte)2 : (byte)1);

    /// <summary>
    /// Mimics SQL Server's Msg 4112 — an ORDER-BY-requiring window function
    /// whose inline <c>OVER (…)</c> has no <c>ORDER BY</c>.
    /// </summary>
    internal static SimulatedSqlException FunctionMustHaveOverWithOrderBy(string functionLowerName) =>
        new($"The function '{functionLowerName}' must have an OVER clause with ORDER BY.", 4112, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5366 — an ORDER-BY-requiring window function
    /// referenced a named window whose definition has no <c>ORDER BY</c>.
    /// Counterpart of Msg 4112 (the inline <c>OVER (…)</c> form), with its own
    /// wording. Probe-confirmed against SQL Server 2025 (2026-08-01): Class 15,
    /// State 3 for the ranking / distribution family and State 2 for the offset
    /// (<c>lag</c> / <c>lead</c>) and value (<c>first_value</c> /
    /// <c>last_value</c>) families.
    /// </summary>
    internal static SimulatedSqlException FunctionMustHaveWindowWithOrderBy(string functionLowerName, bool isRankingFamily) =>
        new($"The function '{functionLowerName}' must have an OVER clause or a WINDOW with ORDER BY.", 5366, 15, isRankingFamily ? (byte)3 : (byte)2);

    /// <summary>
    /// Mimics SQL Server's Msg 5363 — an ordered-set analytic function
    /// (<c>percentile_cont</c> / <c>percentile_disc</c>) referenced a named
    /// window whose definition carries an <c>ORDER BY</c>. Counterpart of
    /// Msg 10758 (the inline form), with its own wording. Probe-confirmed
    /// against SQL Server 2025 (2026-08-01): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException FunctionMayNotHaveOrderByInNamedWindow(string functionLowerName) =>
        new($"The function '{functionLowerName}' may not have ORDER BY in OVER or WINDOW clause.", 5363, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5364 — the frame a named-window reference
    /// resolved to has no <c>ORDER BY</c> to frame against. Shares its wording
    /// with Msg 10756 (the inline form) but carries its own number.
    /// Probe-confirmed against SQL Server 2025 (2026-08-01): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException NamedWindowFrameRequiresOrderBy() =>
        new("Window frame with ROWS or RANGE must have an ORDER BY clause.", 5364, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5365 — named-window definitions reference each
    /// other in a loop (<c>WINDOW a AS (b …), b AS (a …)</c>). A window
    /// referencing *itself* is not this error: real reports it as Msg 5362
    /// (the name isn't in its own scope). Wording verbatim. Probe-confirmed
    /// against SQL Server 2025 (2026-08-01): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException CyclicWindowReferences() =>
        new("Cyclic window references are not permitted.", 5365, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 16211 — one <c>WINDOW</c> clause defined the
    /// same name twice. Wording verbatim. Probe-confirmed against SQL Server
    /// 2025 (2026-08-01): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException DuplicateWindowName() =>
        new("Cannot repeat window name in the WINDOW clause.", 16211, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 153 — fired when a FETCH clause appears
    /// without a preceding OFFSET (FETCH alone is invalid; OFFSET must
    /// always come first). Wording verbatim from the probed server.
    /// </summary>
    internal static SimulatedSqlException FetchInvalidUsageWithoutOffset() =>
        new("Invalid usage of the option next in the FETCH statement.", 153, 15, 2);

    /// <summary>
    /// Msg 153 at state 2 for a cursor <c>FETCH</c> whose <c>NEXT</c>,
    /// <c>PRIOR</c>, <c>FIRST</c> or <c>LAST</c> is followed by a number or a
    /// variable rather than <c>FROM</c>, naming the direction as written —
    /// which is how real reads an <c>ORDER BY … FETCH NEXT</c> its recovering
    /// parser restarts inside (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FetchDirectionWithoutFrom(string direction) =>
        new($"Invalid usage of the option {direction} in the FETCH statement.", 153, 15, 2) { ParserReadsOnPast = true };

    /// <summary>
    /// Mimics SQL Server's Msg 10741 — fired when both <c>TOP</c> and
    /// <c>OFFSET</c> appear on the same SELECT (or subquery). Wording
    /// verbatim, including the "can not" two-word form and the
    /// non-grammatical "a OFFSET" article.
    /// </summary>
    internal static SimulatedSqlException TopAndOffsetMutuallyExclusive() =>
        new("A TOP can not be used in the same query or sub-query as a OFFSET.", 10741, 15, 2);

    /// <summary>
    /// Mimics SQL Server's Msg 10742 — fired when an <c>OFFSET</c> clause
    /// resolves to a negative value at execution time. Wording verbatim,
    /// including the non-grammatical "a OFFSET" article.
    /// </summary>
    internal static SimulatedSqlException OffsetMustNotBeNegative() =>
        new("The offset specified in a OFFSET clause may not be negative.", 10742, 15, 1);

    /// <summary>
    /// Msg 195 for a table-valued system function called as a scalar, whose
    /// name real recognizes as an object (probed 2026-10-11 against SQL Server
    /// 2025), and at state 15 for a name the legacy <c>::</c> prefix doesn't
    /// take (probed 2026-10-16).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedSystemFunction(string name, byte state = 10) => new($"'{name}' is not a recognized function name.", 195, 15, state);

    /// <summary>
    /// Mimics SQL Server error 19049: <c>fn_trace_gettable</c> naming a file
    /// that isn't there (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TraceFileNotFound(string path) =>
        new($"File '{path}' either does not exist or there was an error opening the file. Error = '2(The system cannot find the file specified.)'.", 19049, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 19050: <c>fn_trace_gettable</c> given an empty
    /// or NULL file name (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TraceFileNameInvalid(string path) =>
        new($"Trace file name '{path}' is invalid.", 19050, 16, 10);

    /// <summary>
    /// Mimics SQL Server's Msg 10744 — fired when a <c>FETCH</c> clause
    /// resolves to zero or a negative value at execution time. Wording
    /// verbatim, including the literal "greater then zero" typo from the
    /// real server's error catalog.
    /// </summary>
    internal static SimulatedSqlException FetchMustBeGreaterThanZero() =>
        new("The number of rows provided for a FETCH clause must be greater then zero.", 10744, 15, 1);

    internal static SimulatedSqlException UnrecognizedBuiltInFunction(string name) => new($"'{name}' is not a recognized built-in function name.", 195, 15, 10);

    /// <summary>
    /// Mimics SQL Server's Msg 195 for a one-part name called with a
    /// <c>DISTINCT</c> / <c>ALL</c> quantifier that isn't an aggregate — a
    /// scalar built-in or no built-in at all — naming it as written (probed
    /// 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedAggregateFunction(string name) => new($"'{name}' is not a recognized aggregate function.", 195, 15, 10);

    /// <summary>
    /// Mimics SQL Server's Msg 16200 — <c>APPROX_COUNT_DISTINCT(DISTINCT x)</c>,
    /// raised while the statement parses (severity 15), named in capitals
    /// whatever the spelling (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ApproxCountDistinctRefusesDistinct() =>
        new("The statement failed because 'APPROX_COUNT_DISTINCT' does not support DISTINCT <column-name> parameters. Consider using 'APPROX_COUNT_DISTINCT' without DISTINCT, or COUNT or COUNT_BIG with DISTINCT.", 16200, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8726 — an <c>APPROX_PERCENTILE_CONT</c> /
    /// <c>_DISC</c> fraction written with a <c>DISTINCT</c> / <c>ALL</c>
    /// quantifier and no <c>WITHIN GROUP</c>, which real refuses as a
    /// non-constant input even when the fraction is a literal (probed
    /// 2026-09-27 against SQL Server 2025), or a fraction reading a column of
    /// the aggregate's own query, a binding error a dead branch still raises
    /// (probed 2026-09-29).
    /// </summary>
    internal static SimulatedSqlException PercentileInputNotConstant(string upperName) =>
        new($"Input parameter of {upperName} function must be a constant.", 8726, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 174 — fired when a function is called with the
    /// wrong number of arguments (e.g. <c>ISNULL(x)</c> or
    /// <c>ISNULL(a, b, c)</c>). Callers pass the spelling real reports:
    /// built-ins render lowercase regardless of source casing
    /// (probe-confirmed), while the <c>geography::</c> / <c>geometry::</c>
    /// constructors keep the caller's casing.
    /// </summary>
    internal static SimulatedSqlException FunctionRequiresNArguments(string functionName, int argumentCount, byte state = 1) =>
        new($"The {functionName} function requires {argumentCount} argument(s).", 174, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 5592 state 2: <c>GET_FILESTREAM_TRANSACTION_CONTEXT()</c>
    /// evaluated on a server whose FILESTREAM access level is 0, raised per
    /// evaluation, so a call over no rows answers nothing (probed 2026-10-15
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FilestreamAccessNotEnabled() =>
        new("FILESTREAM feature doesn't have file system access enabled.", 5592, 16, 2);

    /// <summary>
    /// Mimics SQL Server's Msg 1076 — a built-in with an open-ended argument
    /// list (<c>CHOOSE</c>, <c>CHECKSUM</c>) called with fewer than its minimum.
    /// </summary>
    internal static SimulatedSqlException FunctionRequiresAtLeastNArguments(string functionName, int minimum) =>
        new($"Function '{functionName}' requires at least {minimum} argument(s).", 1076, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 280 — <c>TEXTPTR</c> was applied to something
    /// other than a base-table <c>text</c> / <c>ntext</c> / <c>image</c> column
    /// (a literal, a CAST, or any computed expression). Probe-confirmed against
    /// SQL Server 2025 (2026-07-20).
    /// </summary>
    internal static SimulatedSqlException OnlyBaseTableColumnsInTextPtr() =>
        new("Only base table columns are allowed in the TEXTPTR function.", 280, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 6607: the password-encryption machinery
    /// rejected an input — fired by <c>PWDENCRYPT</c> for a clear text over
    /// 128 characters (probe-confirmed at exactly the 128/129 boundary, same
    /// shape for varchar and nvarchar input). Also raised for a
    /// <c>CREATE/ALTER LOGIN</c> password over the same documented 128-char
    /// cap, where real's rejection shape is unverifiable from the reference
    /// instance (its login hits the Msg 15247 permission wall before password
    /// validation) — an approximation flagged in
    /// <c>docs/permissions.md</c>.
    /// </summary>
    internal static SimulatedSqlException PasswordEncryptionInvalidValue() =>
        new("Password Encryption: The value supplied for parameter number 1 is invalid.", 6607, 16, 5);

    /// <summary>
    /// Mimics SQL Server error 155: the first argument to <c>DATEPART</c> /
    /// <c>DATEADD</c> / <c>DATEDIFF</c> / etc. wasn't a recognized datepart
    /// keyword (year / month / day / hour / minute / second / etc.). The
    /// message embeds the calling function's name verbatim
    /// (<c>"... is not a recognized datepart option."</c> for <c>DATEPART</c>,
    /// <c>"... datediff_big option."</c> for <c>DATEDIFF_BIG</c>, etc.) —
    /// probed against SQL Server 2025 (2026-05-08). <c>ISJSON</c>'s type
    /// constraint word raises the same (<c>isjson option</c>, 2026-09-26).
    /// </summary>
    internal static SimulatedSqlException NotARecognizedDatepartOption(string keyword, string functionLowerName) =>
        new($"'{keyword}' is not a recognized {functionLowerName} option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 155 for a FROM clause's <c>{word …}</c> escape
    /// whose word isn't ODBC's <c>oj</c> (probed 2026-10-26 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException NotARecognizedOdbcOuterJoinOption(string word) =>
        new($"'{word}' is not a recognized ODBC outer join option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 155 for ODBC's <c>{fn CONVERT(value, word)}</c>
    /// naming no ODBC type (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NotARecognizedOdbcDatatypeOption(string word) =>
        new($"'{word}' is not a recognized ODBC datatype option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 147 — an aggregate in a WHERE clause that reads
    /// the query's own columns (or none, as <c>COUNT(*)</c>), in a SELECT, an
    /// UPDATE or a DELETE alike; one reading only an enclosing query's columns
    /// is that query's and stands (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInWhereClause() =>
        new("An aggregate may not appear in the WHERE clause unless it is in a subquery contained in a HAVING clause or a select list, and the column being aggregated is an outer reference.", 147, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 265 — a <c>PIVOT</c> <c>IN</c> value, or an
    /// <c>UNPIVOT</c>'s value or name column, named after a column the
    /// operator passes through; real follows it with Msg 8156.
    /// </summary>
    internal static SimulatedSqlException RotatedColumnNameConflict(string column, string operatorName) =>
        new($"The column name \"{column}\" specified in the {operatorName} operator conflicts with the existing column name in the {operatorName} argument.", 265, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 473 — a <c>PIVOT</c> <c>IN</c> value that
    /// doesn't convert to the <c>FOR</c> column's type, following the Msg 8114
    /// the conversion raised (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PivotValueNotConvertible(string value) =>
        new($"The incorrect value \"{value}\" is supplied in the PIVOT operator.", 473, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 406 — a <c>PIVOT</c> over an aggregate whose
    /// answer over NULLs differs from its answer over no rows
    /// (<c>CHECKSUM_AGG</c>, <c>JSON_ARRAYAGG</c>; probed 2026-10-01 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PivotAggregateNotNullInvariant(string functionLowerName) =>
        new($"{functionLowerName} cannot be used in the PIVOT operator because it is not invariant to NULLs.", 406, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 488 — a <c>PIVOT</c> grouping column (any
    /// source column but the aggregate's operand and the <c>FOR</c> column) of
    /// a type real can't compare, reported after the operand's and the
    /// <c>FOR</c> column's name errors (probed 2026-09-28 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException PivotGroupingColumnNotComparable(string column, SqlType type) =>
        new($"Pivot grouping columns must be comparable. The type of column \"{column}\" is \"{type.SqlServerName}\", which is not comparable.", 488, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1015 — an aggregate in a join's <c>ON</c>, in a
    /// <c>SELECT</c>, a joined <c>UPDATE</c> / <c>DELETE</c> or a
    /// <c>MERGE</c>, whether written there or moved there from a subquery
    /// reading only the joining query's columns (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInOnClause() =>
        new("An aggregate cannot appear in an ON clause unless it is in a subquery contained in a HAVING clause or select list, and the column being aggregated is an outer reference.", 1015, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 157 — an aggregate in an <c>UPDATE</c>'s or a
    /// <c>MERGE</c> action's <c>SET</c> list, a subquery's aggregate over the
    /// target's columns included (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInSetList() =>
        new("An aggregate may not appear in the set list of an UPDATE statement.", 157, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5310 — an aggregate a table value constructor
    /// would own: in an <c>INSERT … VALUES</c>, a <c>MERGE</c>'s insert action
    /// and a <c>VALUES</c> derived table alike, while one reading only an
    /// enclosing query's columns belongs to that query (probed 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInValuesList() =>
        new("Aggregates are not allowed in the VALUES list of an INSERT statement.", 5310, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5319 — an aggregate in a <c>MERGE</c>'s
    /// <c>WHEN … AND</c> condition (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInMergeWhenClause() =>
        new("Aggregates are not allowed in a WHEN clause of a MERGE statement.", 5319, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 4101 — an aggregate on an <c>APPLY</c>'s right
    /// side, at any depth, reading only the left side's columns, which would
    /// make the query holding the <c>APPLY</c> own it (probed 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateOverApplyLeftSide() =>
        new("Aggregates on the right side of an APPLY cannot reference columns from the left side.", 4101, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 8124 — an aggregate's operand reading an
    /// enclosing query's column beside a column of another scope, the
    /// aggregate's own included (probed 2026-09-28 against SQL Server 2025:
    /// <c>MAX(t.a + u.c)</c> in a subquery over <c>u</c>, while
    /// <c>MAX(t.a + t.b)</c> and <c>MAX(t.a + @v)</c> belong to <c>t</c>'s
    /// query).
    /// </summary>
    internal static SimulatedSqlException OuterReferenceMixedInAggregate() =>
        new("Multiple columns are specified in an aggregated expression containing an outer reference. If an expression being aggregated contains an outer reference, then that outer reference must be the only column referenced in the expression.", 8124, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 345 — an <c>OUTPUT</c> clause calls a function
    /// that reads data, or that isn't schema-bound and so might (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DataAccessInOutputClause(string functionName) =>
        new($"Function '{functionName}' is not allowed in the OUTPUT clause, because it performs user or system data access, or is assumed to perform this access. A function is assumed by default to perform data access if it is not schemabound.", 345, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10705 — a subquery in a DML statement's
    /// <c>OUTPUT</c> clause, refused ahead of binding its body (probed
    /// 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SubqueryInOutputClause() =>
        new("Subqueries are not allowed in the OUTPUT clause.", 10705, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 158: an aggregate in an <c>OUTPUT</c> clause
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInOutputClause() =>
        new("An aggregate may not appear in the OUTPUT clause.", 158, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5302: an UPDATE's <c>column.WRITE(…)</c> over a
    /// NULL value (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException WriteMutatorOnNull(string columnName) =>
        new($"Mutator 'write()' on '{columnName}' cannot be called on a null value.", 5302, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 582: a <c>.WRITE</c> offset past the value's
    /// end (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException WriteOffsetPastEnd() =>
        new("Offset is greater than the length of the column to be updated in write.", 582, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 583: a negative <c>.WRITE</c> offset or length
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException WriteNegativeOffsetOrLength() =>
        new("Negative offset or length in write.", 583, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 175: an aggregate in a computed column's
    /// expression or a CHECK constraint (probed 2026-10-01 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException AggregateInComputedOrCheck() =>
        new("An aggregate may not appear in a computed column expression or check constraint.", 175, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 330: an <c>OUTPUT … INTO</c> target that is a
    /// view or common table expression, named as written (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputIntoViewTarget(string writtenName) =>
        new($"The target '{writtenName}' of the OUTPUT INTO clause cannot be a view or common table expression.", 330, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 331: an <c>OUTPUT … INTO</c> target carrying an
    /// enabled trigger (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputIntoTriggeredTarget(string writtenName) =>
        new($"The target table '{writtenName}' of the OUTPUT INTO clause cannot have any enabled triggers.", 331, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 332: an <c>OUTPUT … INTO</c> target on either
    /// side of an enabled foreign key, which the message names (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputIntoForeignKeyTarget(string writtenName, string constraintName) =>
        new($"The target table '{writtenName}' of the OUTPUT INTO clause cannot be on either side of a (primary key, foreign key) relationship. Found reference constraint '{constraintName}'.", 332, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 333: an <c>OUTPUT … INTO</c> target carrying an
    /// enabled check constraint or a bound rule, which the message names
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputIntoCheckedTarget(string writtenName, string constraintName) =>
        new($"The target table '{writtenName}' of the OUTPUT INTO clause cannot have any enabled check constraints or any enabled rules. Found check constraint or rule '{constraintName}'.", 333, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1023 — a function's keyword-only argument
    /// written as something else, such as <c>ISJSON(x, 'scalar')</c> (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidParameterSpecifiedFor(int position, string functionLowerName) =>
        new($"Invalid parameter {position} specified for {functionLowerName}.", 1023, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 9810: a datepart keyword is incompatible with
    /// the date-family argument's data type (e.g. <c>DATEPART(hour, dateCol)</c>
    /// against a <c>date</c> column has no time component to extract). The
    /// state is per function and type; see <c>DatePartKinds.RequireCompatible</c>.
    /// </summary>
    internal static SimulatedSqlException DatepartNotSupportedForType(string datepart, string function, string typeName, byte state) =>
        new($"The datepart {datepart} is not supported by date function {function} for data type {typeName}.", 9810, 16, state);

    /// <summary>
    /// Mimics SQL Server error 9806: a datepart keyword is unconditionally
    /// rejected by a function regardless of operand type. Probe-confirmed
    /// against SQL Server 2025 (2026-05-08): <c>DATEDIFF</c> / <c>DATEDIFF_BIG</c>
    /// reject <c>tzoffset</c> and <c>iso_week</c> with this message, with no
    /// trailing "for data type X" clause.
    /// </summary>
    internal static SimulatedSqlException DatepartNotSupportedForFunction(string datepart, string functionLowerName) =>
        new($"The datepart {datepart} is not supported by date function {functionLowerName}.", 9806, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 517: <c>DATEADD</c>'s output value falls
    /// outside the date/time type's representable range. The type-name slot
    /// is the *input* column's type (e.g. <c>'date'</c>), not the abstract
    /// SQL-server type family — verified by probe. The state splits by family:
    /// 1 for the legacy <c>datetime</c>, 2 for <c>smalldatetime</c>, 3 for the
    /// rest (probe-confirmed 2026-09-23 and, for smalldatetime, 2026-10-01).
    /// </summary>
    internal static SimulatedSqlException DateAddOverflow(string typeName) =>
        new($"Adding a value to a '{typeName}' column caused an overflow.", 517, 16, typeName switch
        {
            "datetime" => 1,
            "smalldatetime" => 2,
            _ => 3,
        });

    /// <summary>
    /// Mimics SQL Server error 517 as <c>EOMONTH</c> raises it when its month
    /// offset carries the date out of range: state 1 rather than
    /// <c>DATEADD</c>'s 3, and always naming <c>date</c> whatever the input's
    /// type (probe-confirmed 2026-09-23 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException EOMonthOverflow() =>
        new("Adding a value to a 'date' column caused an overflow.", 517, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 535: <c>DATEDIFF</c> / <c>DATEDIFF_BIG</c>
    /// produced a value outside the result type's range (int for DATEDIFF,
    /// bigint for DATEDIFF_BIG). The function name appears twice in the
    /// message — first naming the function that overflowed, then in the
    /// "Try to use {fn} with a less precise datepart" remediation hint.
    /// Probe-confirmed against SQL Server 2025 (2026-05-08): Class 16, State 0.
    /// </summary>
    internal static SimulatedSqlException DateDiffOverflow(string functionLowerName) =>
        new($"The {functionLowerName} function resulted in an overflow. The number of dateparts separating two date/time instances is too large. Try to use {functionLowerName} with a less precise datepart.", 535, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 506: the <c>ESCAPE</c> clause of a <c>LIKE</c>
    /// predicate received a value that wasn't exactly one character (empty,
    /// multi-char). The displayed value is whatever the expression evaluated
    /// to; SQL Server quotes it with double quotes in the message. State 1,
    /// literal or not (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidEscapeCharacter(string value) =>
        new($"The invalid escape character \"{value}\" was specified in a LIKE predicate.", 506, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 145: an <c>ORDER BY</c> item references a
    /// column or expression that isn't in the SELECT list when
    /// <c>SELECT DISTINCT</c> is specified. The post-DISTINCT row stream no
    /// longer carries the source column, so the reference would be
    /// ambiguous; SQL Server rejects at parse time with this fixed text.
    /// </summary>
    internal static SimulatedSqlException OrderByItemNotInSelectListWithDistinct() =>
        new("ORDER BY items must appear in the select list if SELECT DISTINCT is specified.", 145, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 104: a top-level <c>ORDER BY</c> over a
    /// UNION / INTERSECT / EXCEPT chain names something other than a projected
    /// column — a source column the select list left out, or any expression
    /// over one. The combined stream carries only the projected columns, so
    /// there is nothing else to sort by. A term naming something that binds
    /// nowhere in the first branch's FROM scope gets it too, after that name's
    /// own Msg 207 / 4104.
    /// </summary>
    internal static SimulatedSqlException OrderByItemNotInSelectListWithSetOperator() =>
        new("ORDER BY items must appear in the select list if the statement contains a UNION, INTERSECT or EXCEPT operator.", 104, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 306: a <c>text</c>, <c>ntext</c>, or
    /// <c>image</c> column appeared in a sorting or grouping slot (ORDER BY,
    /// GROUP BY, or as an operand the simulator would otherwise route to
    /// <see cref="IComparable"/>). <c>LIKE</c> and <c>IS NULL</c>/<c>IS NOT
    /// NULL</c> are exempt and dispatch through their dedicated paths before
    /// this check fires. DISTINCT takes <see cref="TypeCannotBeSelectedAsDistinct"/>
    /// instead, and the other non-comparable families take
    /// <see cref="XmlCannotBeComparedOrSorted"/> / <see cref="TypeNotComparableInClause"/>.
    /// State 2, probe-confirmed against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException LobTypesCannotBeComparedOrSorted() =>
        new("The text, ntext, and image data types cannot be compared or sorted, except when using IS NULL or LIKE operator.", 306, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 305: the <c>xml</c> sibling of
    /// <see cref="LobTypesCannotBeComparedOrSorted"/>. Real gives <c>xml</c> its
    /// own number and its own exemption list — <c>IS NULL</c> only, since
    /// <c>LIKE</c> doesn't take an <c>xml</c> operand — and capitalizes the type
    /// name where every neighbouring message lowercases it.
    /// </summary>
    internal static SimulatedSqlException XmlCannotBeComparedOrSorted(byte state = 1) =>
        new("The XML data type cannot be compared or sorted, except when using the IS NULL operator.", 305, 16, state);

    /// <summary>
    /// Mimics SQL Server error 249: the spatial sibling of
    /// <see cref="LobTypesCannotBeComparedOrSorted"/>, and the only one of the
    /// three that names the offending clause rather than the exemptions.
    /// </summary>
    internal static SimulatedSqlException TypeNotComparableInClause(SqlType type, string clause) =>
        new($"The type \"{type.SqlServerName}\" is not comparable. It cannot be used in the {clause} clause.", 249, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4186: an <c>OUTPUT</c> clause read a computed
    /// column whose definition calls a function that isn't schema-bound or
    /// reads data (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputComputedColumnAccessesData(string qualifiedColumn) =>
        new($"Column '{qualifiedColumn}' cannot be referenced in the OUTPUT clause because the column definition contains a subquery or references a function that performs user or system data access. A function is assumed by default to perform data access if it is not schemabound. Consider removing the subquery or function from the column definition or removing the column from the OUTPUT clause.", 4186, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 421: a non-comparable type reached a DISTINCT
    /// projection. Unlike the sorting and grouping slots — which split by family
    /// across Msg 306 / 305 / 249 — DISTINCT reports one message for all of
    /// them, naming the type. The deduping set operators behave the same way
    /// with their own number; see
    /// <see cref="SetOpOperandNotComparable"/>.
    /// </summary>
    internal static SimulatedSqlException TypeCannotBeSelectedAsDistinct(SqlType type) =>
        new($"The {(type is EncryptedSqlType encrypted ? encrypted.DescribedText : type.SqlServerName)} data type cannot be selected as DISTINCT because it is not comparable.", 421, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 628: <c>SAVE TRANSACTION</c> with no
    /// transaction open, state 0, which ends the batch and those that called it
    /// (probed 2026-09-26 and 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SaveTransactionWithoutTransaction() =>
        new("Cannot issue SAVE TRANSACTION when there is no active transaction.", 628, 16, 0) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 3931: a rollback to a savepoint inside a doomed
    /// transaction, which can only be rolled back whole (probed 2026-09-28
    /// against SQL Server 2025). Uncaught it ends the batch and rolls the
    /// transaction back, as Msg 3930 does.
    /// </summary>
    internal static SimulatedSqlException UncommittableTransactionCannotRollBackToSavepoint() =>
        new("The current transaction cannot be committed and cannot be rolled back to a savepoint. Roll back the entire transaction.", 3931, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 3914: a transaction or savepoint name held in a
    /// variable that isn't a string (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TransactionNameTypeInvalid(string typeName) =>
        new($"The data type \"{typeName}\" is invalid for transaction names or savepoint names. Allowed data types are char, varchar, nchar, varchar(max), nvarchar, and nvarchar(max).", 3914, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 266: a procedure or dynamic batch returned
    /// with <c>@@TRANCOUNT</c> other than it entered with. Real raises it at
    /// line 0 against the module, where its caller can catch it (probed
    /// 2026-09-26 against SQL Server 2025); <paramref name="procedure"/> is
    /// empty for dynamic SQL.
    /// </summary>
    internal static SimulatedSqlException TransactionCountMismatch(int previous, int current, string procedure)
    {
        var error = new SimulatedSqlException($"Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = {previous}, current count = {current}.", 266, 16, 2);
        error.PreserveDiagnostics(0, procedure);
        return error;
    }

    /// <summary>
    /// Mimics SQL Server error 120: <c>INSERT … SELECT</c> whose source
    /// projects fewer columns than the destination's column list (explicit
    /// or implied). Distinct from Msg 121 (the "more items" variant).
    /// </summary>
    internal static SimulatedSqlException InsertSelectListFewerThanInsertList() =>
        new("The select list for the INSERT statement contains fewer items than the insert list. The number of SELECT values must match the number of INSERT columns.", 120, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 121: <c>INSERT … SELECT</c> whose source
    /// projects more columns than the destination's column list (explicit
    /// or implied). Distinct from Msg 120 (the "fewer items" variant).
    /// </summary>
    internal static SimulatedSqlException InsertSelectListMoreThanInsertList() =>
        new("The select list for the INSERT statement contains more items than the insert list. The number of SELECT values must match the number of INSERT columns.", 121, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 110: an <c>INSERT … VALUES</c> whose tuples are
    /// wider than the statement's own column list. The VALUES counterpart of
    /// Msg 121; the column-list-less form reports Msg 213 instead.
    /// </summary>
    internal static SimulatedSqlException FewerInsertColumnsThanValues() =>
        new("There are fewer columns in the INSERT statement than values specified in the VALUES clause. The number of values in the VALUES clause must match the number of columns specified in the INSERT statement.", 110, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 109: an <c>INSERT … VALUES</c> whose tuples are
    /// narrower than the statement's own column list. The VALUES counterpart of
    /// Msg 120; the column-list-less form reports Msg 213 instead.
    /// </summary>
    internal static SimulatedSqlException MoreInsertColumnsThanValues() =>
        new("There are more columns in the INSERT statement than values specified in the VALUES clause. The number of values in the VALUES clause must match the number of columns specified in the INSERT statement.", 109, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 239: a <c>WITH</c> prefix declares two or more
    /// CTEs with the same name in one statement.
    /// </summary>
    internal static SimulatedSqlException DuplicateCteName(string name) =>
        new($"Duplicate common table expression name '{name}' was specified.", 239, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 422: a <c>WITH</c> prefix whose statement is a
    /// bare <c>SELECT &lt;expression list&gt;</c> — the one shape real refuses,
    /// naming no CTE and reporting at State 4 (probed 2026-08-05). Any clause
    /// at all on the statement, or a DML target, and real accepts the prefix
    /// however many of its CTEs go unread.
    /// </summary>
    internal static SimulatedSqlException CteDefinedButNotUsed() =>
        new("Common table expression defined but not used.", 422, 16, 4);

    /// <summary>
    /// Mimics SQL Server error 8158: a column-rename list has fewer names
    /// than the rowset it renames produces — a CTE / view body projection or
    /// a table-value-constructor derived table with more columns than its
    /// alias column list. Counterpart to Msg 8159.
    /// </summary>
    internal static SimulatedSqlException HasMoreColumnsThanColumnList(string name) =>
        new($"'{name}' has more columns than were specified in the column list.", 8158, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4502: a view's body, re-bound at a reference,
    /// now projects fewer columns than the names the view recorded at CREATE —
    /// a <c>SELECT *</c> view whose base table lost a column since.
    /// </summary>
    internal static SimulatedSqlException ViewHasMoreColumnNamesThanColumns(string viewName) =>
        new($"View or function '{viewName}' has more column names specified than columns defined.", 4502, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4429: a view or inline function whose body,
    /// as it is read, leads back to it. Defining one is allowed (probed
    /// 2026-12-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ViewReferencesItself(string viewName) =>
        new($"View or function '{viewName}' contains a self-reference. Views or functions cannot reference themselves directly or indirectly.", 4429, 16, 1) { BindsWithBatch = true };

    /// <summary>
    /// Mimics SQL Server error 8159: a column-rename list has more names than
    /// the rowset it renames produces — a CTE / view body projection or a
    /// table-value-constructor derived table with fewer columns than its
    /// alias column list. Counterpart to Msg 8158.
    /// </summary>
    internal static SimulatedSqlException HasFewerColumnsThanColumnList(string name) =>
        new($"'{name}' has fewer columns than were specified in the column list.", 8159, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1086: <c>FOR XML</c> or <c>FOR JSON</c> over a
    /// set operation anywhere but in a statement's own query (probed
    /// 2026-12-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForClauseOverSetOperation() =>
        new("The FOR XML and FOR JSON clauses are invalid in views, inline functions, derived tables, and subqueries when they contain a set operator. To work around, wrap the SELECT containing a set operator using derived table or common table expression or view and apply FOR XML or FOR JSON on top of it.", 1086, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 8155: a table-value-constructor derived table
    /// (<c>(VALUES …) alias</c>) carries no column-alias list, so column
    /// <paramref name="columnPosition"/> of <paramref name="alias"/> is
    /// unnamed. Real SQL Server requires the list on a VALUES-in-FROM source.
    /// </summary>
    internal static SimulatedSqlException NoColumnNameSpecified(int columnPosition, string alias) =>
        new($"No column name was specified for column {columnPosition} of '{alias}'.", 8155, 16, 2);

    /// <summary>
    /// Msg 8155 for a derived table with several unnamed columns and no
    /// column-alias list. Real reports one error per unnamed column in a
    /// single exception rather than stopping at the first (probe-confirmed:
    /// <c>(SELECT 1, 2) s</c> reports columns 1 and 2), so the whole run is
    /// reproduced for <c>Errors</c> and <c>Message</c> parity.
    /// </summary>
    internal static SimulatedSqlException NoColumnNamesSpecified(List<int> columnPositions, string alias)
    {
        var errors = new SimulatedError[columnPositions.Count];
        var lines = new string[columnPositions.Count];
        for (var i = 0; i < columnPositions.Count; i++)
        {
            lines[i] = $"No column name was specified for column {columnPositions[i]} of '{alias}'.";
            errors[i] = new SimulatedError(@class: 16, lineNumber: 0, lines[i], 8155, procedure: "", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 2);
        }
        return new(string.Join('\n', lines), errors);
    }

    /// <summary>
    /// Mimics SQL Server error 10709: the rows of a table value constructor
    /// (<c>VALUES (…), (…)</c>) don't all have the same number of columns.
    /// </summary>
    internal static SimulatedSqlException TableValueConstructorRowArityMismatch() =>
        new("The number of columns for each row in a table value constructor must be the same.", 10709, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 240: anchor and recursive parts of a recursive
    /// CTE produce different per-column types. Recursive CTEs require strict
    /// type equality (no Promote-style widening), unlike regular UNION ALL.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteTypeMismatch(string columnName, string cteName) =>
        new($"Types don't match between the anchor and the recursive part in column \"{columnName}\" of recursive query \"{cteName}\".", 240, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 247: an anchor branch (no self-reference)
    /// appears after a recursive branch (self-reference) in a recursive CTE's
    /// UNION ALL chain. All anchors must precede all recursive branches.
    /// </summary>
    internal static SimulatedSqlException AnchorAfterRecursive(string cteName) =>
        new($"An anchor member was found in the recursive part of recursive query \"{cteName}\".", 247, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 252: a recursive CTE doesn't have a top-level
    /// <c>UNION ALL</c> operator. Fires when the body has a self-reference
    /// without UNION ALL splitting it from an anchor, or when a UNION (dedupe)
    /// is used instead of UNION ALL.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteMissingUnionAll(string cteName) =>
        new($"Recursive common table expression '{cteName}' does not contain a top-level UNION ALL operator.", 252, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 460: the recursive member used SELECT DISTINCT.
    /// Probe-confirmed verbatim 2026-07-31.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteDistinctNotAllowed(string cteName) =>
        new($"DISTINCT operator is not allowed in the recursive part of a recursive common table expression '{cteName}'.", 460, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 462: the recursive member used an outer join.
    /// Probe-confirmed verbatim 2026-07-31.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteOuterJoinNotAllowed(string cteName) =>
        new($"Outer join is not allowed in the recursive part of a recursive common table expression '{cteName}'.", 462, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 467: the recursive member used GROUP BY, HAVING
    /// or an aggregate. Probe-confirmed verbatim 2026-07-31.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteGroupingNotAllowed(string cteName) =>
        new($"GROUP BY, HAVING, or aggregate functions are not allowed in the recursive part of a recursive common table expression '{cteName}'.", 467, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4190: the recursive member, or a derived table
    /// in it but not a view it reads, holds a <c>PIVOT</c>; an <c>UNPIVOT</c>
    /// is allowed (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RecursiveCtePivotNotAllowed(string cteName) =>
        new($"PIVOT operator is not allowed in the recursive part of a recursive common table expression '{cteName}'.", 4190, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 461: the recursive member of a recursive CTE
    /// used TOP, OFFSET or FETCH, which would make the recursion's row set
    /// depend on an unordered limit. Probe-confirmed verbatim 2026-07-31.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteTopNotAllowed(string cteName) =>
        new($"The TOP or OFFSET operator is not allowed in the recursive part of a recursive common table expression '{cteName}'.", 461, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 253: a single recursive branch references the
    /// CTE more than once. Each recursive branch must contain exactly one
    /// self-reference.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteMultipleReferences(string cteName) =>
        new($"Recursive member of a common table expression '{cteName}' has multiple recursive references.", 253, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 466: a recursive member holds a <c>UNION</c>,
    /// where <c>UNION ALL</c> passes.
    /// </summary>
    internal static SimulatedSqlException RecursiveCteUnionNotAllowed(string cteName) =>
        new($"UNION operator is not allowed in the recursive part of a recursive common table expression '{cteName}'.", 466, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 5336: a recursive member refers to its CTE on
    /// the right of an <c>EXCEPT</c>.
    /// </summary>
    internal static SimulatedSqlException RecursiveReferenceUnderExcept() =>
        new("Recursive references are not allowed on the right hand side of an EXCEPT operator in the recursive part of recursive CTEs.", 5336, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 530: the recursive CTE's iteration count
    /// exceeded MAXRECURSION. The literal <paramref name="limit"/> appears
    /// in the message — overrides via <c>OPTION (MAXRECURSION N)</c> are
    /// reflected. <c>MAXRECURSION 0</c> disables the check. It ends the batch
    /// and the transaction (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MaxRecursionExceeded(int limit) =>
        new($"The statement terminated. The maximum recursion {limit} has been exhausted before statement completion.", 530, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1033: <c>ORDER BY</c> appears inside a CTE
    /// body without an accompanying <c>TOP</c> / <c>OFFSET</c> / <c>FOR XML</c>.
    /// Real SQL Server's wording lists the broader set of contexts (views,
    /// inline functions, derived tables, subqueries, common table expressions);
    /// the simulator enforces the rule for CTE bodies only.
    /// </summary>
    internal static SimulatedSqlException OrderByInvalidInCte() =>
        new("The ORDER BY clause is invalid in views, inline functions, derived tables, subqueries, and common table expressions, unless TOP, OFFSET or FOR XML is also specified.", 1033, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 108: a positional <c>ORDER BY</c> ordinal
    /// (e.g. <c>order by 0</c>, <c>order by 5</c> with only 3 columns) is
    /// outside the projection's column count. The validation is 1-based.
    /// </summary>
    internal static SimulatedSqlException OrderByPositionOutOfRange(int position) =>
        new($"The ORDER BY position number {position} is out of range of the number of items in the select list.", 108, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 408: an <c>ORDER BY</c> term folds to a constant
    /// (<c>'x'</c>, <c>1 + 0</c>, <c>CAST(1 AS int)</c>, <c>NULL</c>).
    /// <paramref name="position"/> is the term's 1-based index in the ORDER BY
    /// list. A signed integer literal is the ordinal form and lands on Msg 108
    /// instead; a variable, a subquery, a UDF call and any server- or
    /// session-state function all sort fine (probe-confirmed).
    /// </summary>
    internal static SimulatedSqlException ConstantExpressionInOrderBy(int position) =>
        new($"A constant expression was encountered in the ORDER BY list, position {position}.", 408, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1008: an <c>ORDER BY</c> term is a bare variable,
    /// which real reads as a variable column position rather than a sort
    /// expression. A variable inside a larger expression (<c>@v + 1</c>) is
    /// accepted (probe-confirmed). <paramref name="position"/> is the term's
    /// 1-based index in the ORDER BY list.
    /// </summary>
    internal static SimulatedSqlException VariableInOrderByPosition(int position) =>
        new($"The SELECT item identified by the ORDER BY number {position} contains a variable as part of the expression identifying a column position. Variables are only allowed when ordering by an expression referencing a column name.", 1008, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4108 — a windowed (OVER) function appeared
    /// somewhere other than the SELECT projection or ORDER BY: WHERE, HAVING,
    /// GROUP BY, ON, etc.
    /// </summary>
    internal static SimulatedSqlException WindowedFunctionInWrongClause() =>
        new("Windowed functions can only appear in the SELECT or ORDER BY clauses.", 4108, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10759 — <c>DISTINCT</c> isn't allowed in
    /// combination with the <c>OVER</c> clause (e.g. <c>COUNT(DISTINCT x) OVER (...)</c>).
    /// </summary>
    internal static SimulatedSqlException DistinctNotAllowedInOver() =>
        new("Use of DISTINCT is not allowed with the OVER clause.", 10759, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4113 — an aggregate that has no windowed form
    /// (<c>STRING_AGG</c> at state 4, <c>APPROX_COUNT_DISTINCT</c> without
    /// <c>ALL</c> at state 5, named as written, the <c>APPROX_PERCENTILE</c>
    /// pair at state 8) was used with <c>OVER</c>.
    /// </summary>
    internal static SimulatedSqlException FunctionNotValidForOver(string functionLowerName, byte state = 4) =>
        new($"The function '{functionLowerName}' is not a valid windowing function, and cannot be used with the OVER clause.", 4113, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 4113 at severity 16 — a user-defined scalar
    /// function written with <c>OVER</c>, which real's grammar reads as a
    /// user-defined aggregate's call and its binder refuses, naming the
    /// function as written, schema included (probed 2026-10-26 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException UserFunctionNotValidForOver(MultiPartName name) =>
        new($"The function '{name}' is not a valid windowing function, and cannot be used with the OVER clause.", 4113, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4109 — a windowed function inside an aggregate's
    /// or another windowed function's argument.
    /// </summary>
    internal static SimulatedSqlException WindowedFunctionInAggregate() =>
        new("Windowed functions cannot be used in the context of another windowed function or aggregate.", 4109, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10751 — a percentile function's <c>WITHIN
    /// GROUP</c> ordering named more than one expression: state 2 for the
    /// <c>APPROX_PERCENTILE</c> pair (probed 2026-09-26 against SQL Server
    /// 2025), state 1 for the windowed <c>PERCENTILE_CONT</c> /
    /// <c>PERCENTILE_DISC</c> (probed 2026-10-01).
    /// </summary>
    internal static SimulatedSqlException WithinGroupNeedsOneExpression(string functionLowerName, byte state = 2) =>
        new($"The ORDER BY in WITHIN GROUP clause of '{functionLowerName}' function must have exactly one expression.", 10751, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 4116 — <c>NTILE(N)</c> requires <c>N</c> to be a
    /// positive integer, literal or variable alike. Probe-confirmed against SQL
    /// Server 2025 (2026-09-23): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException NTileBucketCountMustBePositive() =>
        new("The function 'ntile' takes only a positive int or bigint expression as its input.", 4116, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4195 — <c>NTILE</c>'s bucket count reads a
    /// column of its own query level (an outer one is allowed). Probed
    /// 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException NTileColumnReferenceNotAllowed(string column) =>
        new($"The reference to column \"{column}\" is not allowed in an argument to the NTILE function. Only references to columns at an outer scope or standalone expressions and subqueries are allowed here.", 4195, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10752 — an explicit <c>ROWS</c> / <c>RANGE</c>
    /// frame specification was supplied for a function that doesn't accept
    /// one (ranking functions: <c>row_number</c> / <c>rank</c> /
    /// <c>dense_rank</c> / <c>ntile</c>; offset functions: <c>lag</c> /
    /// <c>lead</c>). Probe-confirmed against SQL Server 2025 (2026-05-12):
    /// Class 15, State 1 for LAG/LEAD and State 3 for the ranking and
    /// distribution family.
    /// </summary>
    internal static SimulatedSqlException FunctionMayNotHaveWindowFrame(string functionLowerName, bool isRankingFamily) =>
        new($"The function '{functionLowerName}' may not have a window frame.", 10752, 15, isRankingFamily ? (byte)3 : (byte)1);

    /// <summary>
    /// Mimics SQL Server's Msg 10756 — an explicit <c>ROWS</c> or <c>RANGE</c>
    /// frame was supplied without an <c>ORDER BY</c> clause inside the same
    /// <c>OVER</c>. Probe-confirmed against SQL Server 2025 (2026-05-12):
    /// Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException WindowFrameRequiresOrderBy() =>
        new("Window frame with ROWS or RANGE must have an ORDER BY clause.", 10756, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4193 — a frame whose end bound comes before its
    /// start: <c>N FOLLOWING AND N PRECEDING</c> (state 1), <c>N FOLLOWING AND
    /// CURRENT ROW</c> (state 4) or <c>CURRENT ROW AND N PRECEDING</c> (state
    /// 5), each worded for its pair (probed 2026-05-12 and 2026-10-19 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FrameEndsBeforeStart(string startWord, string endWord, byte state) =>
        new($"'BETWEEN {startWord} AND {endWord}' is not a valid window frame and cannot be used with the OVER clause.", 4193, 16, state);

    /// <summary>
    /// Mimics SQL Server's Msg 4194 — a <c>RANGE</c> frame used a numeric-
    /// offset bound (<c>N PRECEDING</c> / <c>N FOLLOWING</c>). Real SQL
    /// Server restricts <c>RANGE</c> to <c>UNBOUNDED PRECEDING</c> /
    /// <c>UNBOUNDED FOLLOWING</c> / <c>CURRENT ROW</c> (the value-based
    /// offset form requires a separately licensed feature surface).
    /// Probe-confirmed against SQL Server 2025 (2026-05-12): Class 16,
    /// State 1.
    /// </summary>
    internal static SimulatedSqlException RangeFrameOnlySupportsUnboundedAndCurrentRow() =>
        new("RANGE is only supported with UNBOUNDED and CURRENT ROW window frame delimiters.", 4194, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10757 — a non-ordered-set aggregate (anything
    /// other than <c>STRING_AGG</c> in this simulator's surface) was given a
    /// <c>WITHIN GROUP (ORDER BY ...)</c> clause. Function name is
    /// SQL-lowercase (<c>max</c>, <c>sum</c>, etc.).
    /// </summary>
    internal static SimulatedSqlException FunctionMayNotHaveWithinGroup(string functionLowerName) =>
        new($"The function '{functionLowerName}' may not have a WITHIN GROUP clause.", 10757, 15, 9);

    /// <summary>
    /// Mimics SQL Server's Msg 10753 — an ordered-set analytic function
    /// (<c>percentile_cont</c> / <c>percentile_disc</c>) was used without the
    /// required <c>OVER</c> clause. Probe-confirmed against SQL Server 2025
    /// (2026-05-27): Class 15, State 3.
    /// </summary>
    internal static SimulatedSqlException FunctionMustHaveOverClause(string functionLowerName, byte state = 3) =>
        new($"The function '{functionLowerName}' must have an OVER clause.", 10753, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 10754: an ordered-set function written without
    /// its <c>WITHIN GROUP</c> clause.
    /// </summary>
    internal static SimulatedSqlException FunctionMustHaveWithinGroup(string functionLowerName, byte state) =>
        new($"The function '{functionLowerName}' must have a WITHIN GROUP clause.", 10754, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 10755: <c>LAG</c> / <c>LEAD</c> handed other
    /// than one to three arguments.
    /// </summary>
    internal static SimulatedSqlException OffsetFunctionArgumentCount(string functionLowerName) =>
        new($"The function '{functionLowerName}' takes between 1 and 3 arguments.", 10755, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4114: a ranking window function, written with
    /// its <c>OVER</c> clause, handed the wrong number of arguments.
    /// </summary>
    internal static SimulatedSqlException RankingFunctionArgumentCount(string functionLowerName, int count) =>
        new($"The function '{functionLowerName}' takes exactly {count} argument(s).", 4114, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 10758 — an ordered-set analytic function
    /// (<c>percentile_cont</c> / <c>percentile_disc</c>) supplied an
    /// <c>ORDER BY</c> inside its <c>OVER</c> clause; the ordering must come
    /// from <c>WITHIN GROUP</c> instead. Probe-confirmed against SQL Server
    /// 2025 (2026-05-27): Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException FunctionMayNotHaveOrderByInOver(string functionLowerName) =>
        new($"The function '{functionLowerName}' may not have ORDER BY in OVER clause.", 10758, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8727 — the percentile argument to
    /// <c>PERCENTILE_CONT</c> / <c>PERCENTILE_DISC</c> evaluated outside the
    /// closed interval <c>[0, 1]</c> (or was NULL). Raised at runtime once the
    /// argument value is known. Probe-confirmed against SQL Server 2025
    /// (2026-05-27): Class 16, State 1.
    /// </summary>
    internal static SimulatedSqlException PercentileInputOutOfRange() =>
        new("Input parameter of percentile function is outside of range [0, 1].", 8727, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server's Msg 5308 — an <c>OVER (ORDER BY …)</c> or
    /// <c>WITHIN GROUP (ORDER BY …)</c> term folds to an <c>int</c> constant
    /// that could pass for a column index (<c>1</c>, <c>1 + 1</c>,
    /// <c>ABS(-1)</c>, <c>LEN('abc')</c>). The projection-level ORDER BY
    /// accepts ordinals; these inner ORDER BY positions carry no ordinal
    /// semantics, so real has nothing to bind the number to. A folded
    /// constant of any other shape lands on
    /// <see cref="ConstantNotAllowedInOrderedAggregate"/> instead.
    /// </summary>
    internal static SimulatedSqlException IntegerIndexNotAllowedInOrderedAggregate() =>
        new("Windowed functions, aggregates and NEXT VALUE FOR functions do not support integer indices as ORDER BY clause expressions.", 5308, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5309 — an <c>OVER (ORDER BY …)</c> or
    /// <c>WITHIN GROUP (ORDER BY …)</c> term folds to a constant that isn't
    /// index-shaped: a string, a <c>NULL</c>, a non-<c>int</c> number, or an
    /// <c>int</c> below 1 (<c>'x'</c>, <c>1.5</c>, <c>0</c>, <c>-1</c>,
    /// <c>CAST(1 AS bigint)</c>). Probe-confirmed against SQL Server 2025:
    /// Class 15, State 1, and it reaches the named-window (<c>WINDOW w AS</c>)
    /// and <c>NEXT VALUE FOR … OVER</c> forms alike.
    /// </summary>
    internal static SimulatedSqlException ConstantNotAllowedInOrderedAggregate() =>
        new("Windowed functions, aggregates and NEXT VALUE FOR functions do not support constants as ORDER BY clause expressions.", 5309, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8729 — a RANGE window frame's ORDER BY keys
    /// declare more than 900 bytes between them, raised while compiling.
    /// Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException RangeFrameOrderByTooWide(int totalBytes) =>
        new($"ORDER BY list of RANGE window frame has total size of {totalBytes} bytes. Largest size supported is 900 bytes.", 8729, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8728 — a window whose frame is <c>RANGE</c>
    /// (written, or the default an <c>ORDER BY</c> confers on a frame-taking
    /// function) orders by an expression of a MAX / LOB type. Probe-confirmed
    /// against SQL Server 2025 (2026-08-05): Class 16, State 1, verbatim
    /// wording, and it is one of the rare errors that rolls the whole
    /// transaction back — hence <see cref="SimulatedSqlException.AbortsTransaction"/>.
    /// </summary>
    internal static SimulatedSqlException RangeFrameOrderByCannotContainLobType() =>
        new("ORDER BY list of RANGE window frame cannot contain expressions of LOB type.", 8728, 16, 1)
        {
            AbortsTransaction = true,
        };

    /// <summary>
    /// Mimics SQL Server's Msg 8133 — every result expression in a
    /// <c>CASE</c> specification is a bare <c>NULL</c> literal. SQL Server
    /// requires at least one branch (THEN body or explicit ELSE) to be a
    /// typed expression so the result type can be inferred. An absent ELSE
    /// is treated as implicit NULL — so a single <c>WHEN cond THEN NULL</c>
    /// with no ELSE also fires Msg 8133. Probe-confirmed against SQL Server
    /// 2025 (2026-05-11): Class 16, State 1, verbatim wording. Also fires
    /// for <c>IIF(cond, NULL, NULL)</c> (real SQL Server desugars IIF to
    /// CASE); <c>COALESCE(NULL, NULL)</c> takes a different path (Msg 4127)
    /// and <c>NULLIF</c> a third (Msg 4151).
    /// </summary>
    internal static SimulatedSqlException AllResultsInCaseAreNull() =>
        new("At least one of the result expressions in a CASE specification must be an expression other than the NULL constant.", 8133, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8730 — a negative <c>LAG</c> / <c>LEAD</c>
    /// offset, raised when the statement runs: state 1 for a written constant,
    /// 2 for a variable or column. Probe-confirmed against SQL Server 2025
    /// (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException NegativeLagLeadOffset(byte state) =>
        new("Offset parameter for Lag and Lead functions cannot be a negative value.", 8730, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server's Msg 10738 — an <c>INSERT … VALUES</c> list of more
    /// than 1000 rows. Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException TooManyInsertRowValues() =>
        new("The number of row value expressions in the INSERT statement exceeds the maximum allowed number of 1000 row values.", 10738, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8733 — a <c>STRING_AGG</c> separator that is
    /// neither a variable nor a constant, raised while compiling.
    /// Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException StringAggSeparatorNotLiteralOrVariable() =>
        new("Separator parameter for STRING_AGG must be a string literal or variable.", 8733, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server's Msg 263 — a bare <c>*</c> in a SELECT with no FROM
    /// clause. Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException MustSpecifyTableToSelectFrom() =>
        new("Must specify table to select from.", 263, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 107 — a qualified <c>t.*</c> whose qualifier
    /// names no source in scope. Probe-confirmed against SQL Server 2025
    /// (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException ColumnPrefixDoesNotMatch(string qualifier) =>
        new($"The column prefix '{qualifier}' does not match with a table name or alias name used in the query.", 107, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 569 — <c>sys.dm_exec_sql_text</c> given a
    /// handle shorter than a SQL handle or of a type it doesn't take. State 4,
    /// probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException InvalidSqlTextHandle() => InvalidDmvHandle("dm_exec_sql_text", 4);

    /// <summary>
    /// Mimics SQL Server's Msg 569 — a handle DMV function given a handle
    /// shorter than a plan handle: state 5 from <c>sys.dm_exec_query_plan</c>
    /// and <c>sys.dm_exec_text_query_plan</c>, 10 from
    /// <c>sys.dm_exec_plan_attributes</c>, 4 from <c>sys.dm_exec_sql_text</c>
    /// (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidDmvHandle(string function, byte state) =>
        new($"The handle that was passed to {function} was invalid.", 569, 16, state);

    /// <summary>
    /// Mimics SQL Server's Msg 12413 — <c>sys.dm_exec_sql_text</c> given a
    /// statement SQL handle (type byte 9), which only Query Store resolves.
    /// Probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException StatementSqlHandleNotProcessed() =>
        new("Cannot process statement SQL handle. Try querying the sys.query_store_query_text view instead.", 12413, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 11529 — <c>sp_describe_first_result_set</c>'s
    /// batch fails on every path, as a missing object makes it. Probe-confirmed
    /// against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException MetadataCouldNotBeDetermined() =>
        new("The metadata could not be determined because every code path results in an error; see previous errors for some of these.", 11529, 16, 1);

    /// <summary>
    /// Mimics SQL Server errors 11509, 11511 and 11512: two paths of the
    /// described batch send first result sets of different shapes, each named
    /// with its procedure, a procedure's ahead of the batch's (this and the
    /// describe refusals below probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DescribedSetsConflict((string Statement, string Procedure) first, (string Statement, string Procedure) second)
    {
        if (first.Procedure.Length == 0 && second.Procedure.Length != 0)
            (first, second) = (second, first);
        const string start = "The metadata could not be determined because the statement";
        return (first.Procedure.Length, second.Procedure.Length) switch
        {
            (0, _) => new($"{start} '{first.Statement}' is not compatible with the statement '{second.Statement}'.", 11509, 16, 1),
            (_, 0) => new($"{start} '{first.Statement}' in procedure '{first.Procedure}' is not compatible with the statement '{second.Statement}' in the main batch.", 11511, 16, 1),
            _ => new($"{start} '{first.Statement}' in procedure '{first.Procedure}' is not compatible with the statement '{second.Statement}' in procedure '{second.Procedure}'.", 11512, 16, 1),
        };
    }

    /// <summary>Mimics SQL Server errors 11513 and 11514: a described path runs text only its execution knows.</summary>
    internal static SimulatedSqlException DescribedDynamicSql(string statement, string procedure) => procedure.Length == 0
        ? new($"The metadata could not be determined because statement '{statement}' contains dynamic SQL.  Consider using the WITH RESULT SETS clause to explicitly describe the result set.", 11513, 16, 1)
        : new($"The metadata could not be determined because statement '{statement}' in procedure '{procedure}'  contains dynamic SQL.  Consider using the WITH RESULT SETS clause to explicitly describe the result set.", 11514, 16, 1);

    /// <summary>Mimics SQL Server errors 11519 and 11520: a described path calls an extended procedure.</summary>
    internal static SimulatedSqlException DescribedExtendedProcedure(string statement, string procedure) =>
        new($"The metadata could not be determined because statement '{statement}' {InProcedure(procedure)}invokes an extended stored procedure.", procedure.Length == 0 ? 11519 : 11520, 16, 1);

    /// <summary>Mimics SQL Server error 11521: a described query's columns depend on a parameter nothing declares.</summary>
    internal static SimulatedSqlException DescribedUndeclaredParameter(string statement) =>
        new($"The metadata could not be determined because statement '{statement}' uses an undeclared parameter in a context that affects its metadata.", 11521, 16, 1);

    /// <summary>Mimics SQL Server errors 11525 and 11526: a described path reads or writes a temporary table.</summary>
    internal static SimulatedSqlException DescribedTemporaryTable(string statement, string procedure) => procedure.Length == 0
        ? new($"The metadata could not be determined because statement '{statement}' uses a temp table.  Metadata discovery only supports temp tables when analyzing a single-statement batch.", 11525, 16, 1)
        : new($"The metadata could not be determined because statement '{statement}' in procedure '{procedure}' uses a temp table.", 11526, 16, 1);

    /// <summary>Mimics SQL Server errors 11527 and 11528: a described path sends rows of a kind describing can't read, a <c>FETCH</c>'s among them.</summary>
    internal static SimulatedSqlException DescribedUnsupportedStatement(string statement, string procedure) =>
        new($"The metadata could not be determined because statement '{statement}' {InProcedure(procedure)}does not support metadata discovery.", procedure.Length == 0 ? 11527 : 11528, 16, 1);

    private static string InProcedure(string procedure) => procedure.Length == 0 ? "" : $"in procedure '{procedure}' ";

    /// <summary>Mimics SQL Server error 11530: every path of the described batch ends in an error it raises itself.</summary>
    internal static SimulatedSqlException DescribedBatchNeverEnds() =>
        new("The metadata could not be determined because there are no code paths that reach the end of the batch.", 11530, 16, 1);

    /// <summary>Mimics SQL Server error 11531: <c>sys.dm_exec_describe_first_result_set_for_object</c> of something that is neither a procedure nor a trigger.</summary>
    internal static SimulatedSqlException DescribedObjectNotProcedure(int objectId) =>
        new($"The object id '{objectId}' passed to sys.dm_exec_describe_first_result_set_for_object refers to an object which is not a T-SQL procedure or trigger.", 11531, 16, 1);

    /// <summary>Mimics SQL Server error 11532: <c>sys.dm_exec_describe_first_result_set_for_object</c> of an id that names no object.</summary>
    internal static SimulatedSqlException DescribedObjectMissing(int objectId) =>
        new($"The object id '{objectId}' passed to sys.dm_exec_describe_first_result_set_for_object was invalid.", 11532, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 198: <c>FOR BROWSE</c> on a set operation.
    /// Probe-confirmed against SQL Server 2025 (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException BrowseModeWithSetOperator() =>
        new("Browse mode is invalid for statements containing a UNION, INTERSECT or EXCEPT operator.", 198, 15, 1);

    /// <summary>Msg 114: <c>FOR BROWSE</c> on a <c>SELECT</c> that assigns variables (probed 2026-12-27 against SQL Server 2025).</summary>
    internal static SimulatedSqlException BrowseModeWithAssignment() =>
        new("Browse mode is invalid for a statement that assigns values to a variable.", 114, 15, 1);

    /// <summary>Msg 171: <c>FOR BROWSE</c> on the query an <c>INSERT</c> or <c>SELECT INTO</c> writes from (probed 2026-12-27 against SQL Server 2025).</summary>
    internal static SimulatedSqlException BrowseModeInWriteStatement() =>
        new("Browse mode cannot be used with INSERT, SELECT INTO, or UPDATE statements.", 171, 15, 1);

    /// <summary>Msg 176: <c>FOR BROWSE</c> in a view, an inline function, a CTE, a derived table or a subquery (probed 2026-12-27 against SQL Server 2025).</summary>
    internal static SimulatedSqlException BrowseModeInViews() =>
        new("The FOR BROWSE clause is no longer supported in views.", 176, 15, 1);

    /// <summary>Msg 16907: <c>FOR BROWSE</c> on a cursor's query (probed 2026-12-27 against SQL Server 2025).</summary>
    internal static SimulatedSqlException BrowseModeInCursor() =>
        new("'FOR BROWSE' is not allowed in cursor statements.", 16907, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 11501 — <c>sp_describe_first_result_set</c>'s
    /// batch doesn't compile, reported after the batch's own errors.
    /// Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException BatchCouldNotBeAnalyzed(byte state = 1) =>
        new("The batch could not be analyzed because of compile errors.", 11501, 16, state);

    /// <summary>
    /// Mimics SQL Server error 214 for a system procedure's
    /// <c>nvarchar(max)</c> argument passed <c>NULL</c> —
    /// <c>sp_describe_undeclared_parameters NULL</c> (state 21).
    /// Probe-confirmed against SQL Server 2025 (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException ProcedureExpectsNVarcharMaxParameter(string parameterName) =>
        new($"Procedure expects parameter '@{parameterName}' of type 'nvarchar(max)'.", 214, 16, 21);

    /// <summary>
    /// Mimics SQL Server error 11552: <c>sp_describe_first_result_set</c>'s
    /// browse mode outside 0 .. 2 (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException BrowseInformationModeNotValid() =>
        new("The @browse_information_mode parameter expects a tinyint with values 0, 1 or 2.", 11552, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11503: <c>sp_describe_undeclared_parameters</c>
    /// met two undeclared parameters in one expression (<c>@a = @b</c>), where
    /// neither can type the other. Probe-confirmed against SQL Server 2025
    /// (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException TwoUntypedParameters(string first, string second) =>
        new($"The parameter type cannot be deduced because a single expression contains two untyped parameters, '@{first}' and '@{second}'.", 11503, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11506: nothing in the batch implies a type for
    /// the undeclared parameter (<c>SELECT @p</c>). Probe-confirmed against
    /// SQL Server 2025 (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException ParameterTypeNotUnique(string name) =>
        new($"The parameter type for '@{name}' cannot be uniquely deduced; two possibilities are 'sql_variant' and 'xml'.", 11506, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11507: the only place the undeclared parameter
    /// meets admits no type (<c>date_column + @p</c>). Probe-confirmed
    /// against SQL Server 2025 (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException NoValidParameterType(string name) =>
        new($"The parameter type for '@{name}' cannot be deduced because no type would make the query valid.", 11507, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11508: an undeclared parameter appears more
    /// than once in the batch <c>sp_describe_undeclared_parameters</c>
    /// analyzes. Probe-confirmed against SQL Server 2025 (2026-09-26).
    /// </summary>
    internal static SimulatedSqlException UndeclaredParameterUsedTwice(string name) =>
        new($"The undeclared parameter '@{name}' is used more than once in the batch being analyzed.", 11508, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4127 — every argument of a <c>COALESCE</c> is a
    /// bare <c>NULL</c> literal (parentheses see through), raised while
    /// compiling. Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException AllCoalesceArgumentsAreNull() =>
        new("At least one of the arguments to COALESCE must be an expression that is not the NULL constant.", 4127, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8184 — every argument of a
    /// <c>BINARY_CHECKSUM</c> is a bare <c>NULL</c> literal, leaving nothing to
    /// hash; raised while compiling. Probe-confirmed against SQL Server 2025
    /// (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException NoComparableBinaryChecksumColumns() =>
        new("Error in binarychecksum. There are no comparable columns in the binarychecksum input.", 8184, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4151 — <c>NULLIF</c>'s first argument is a bare
    /// <c>NULL</c> literal (parentheses see through), raised while compiling.
    /// Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException NullIfFirstArgumentIsNull() =>
        new("The type of the first argument to NULLIF cannot be the NULL constant because the type of the first argument has to be known.", 4151, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 148 — the string operand of <c>WAITFOR DELAY</c>
    /// or <c>WAITFOR TIME</c> wasn't a valid time format. Probe-
    /// confirmed against SQL Server 2025 (2026-05-11): Class 15, State 1,
    /// verbatim wording. Valid format is <c>HH:MM:SS[.fff]</c> with hours
    /// 0-23 and no leading sign. Negative, day-component, and over-24h
    /// strings all surface this same error.
    /// </summary>
    internal static SimulatedSqlException IncorrectWaitForTimeSyntax(string value) =>
        new($"Incorrect time syntax in time string '{value}' used with WAITFOR.", 148, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 9815 — the operand of <c>WAITFOR DELAY</c>
    /// (or <c>WAITFOR TIME</c>) is a variable of a type other than a string,
    /// <c>int</c>, <c>smallint</c> or <c>datetime</c>; the <c>time</c> type is
    /// paradoxically among them. It ends only its statement. Probe-confirmed
    /// against SQL Server 2025 (2026-05-11 and 2026-10-02): Class 16, State
    /// 0, verbatim wording.
    /// </summary>
    internal static SimulatedSqlException WaitForOperandTypeRefused(string typeName) =>
        new($"Waitfor delay and waitfor time cannot be of type {typeName}.", 9815, 16, 0);

    /// <summary>
    /// Mimics SQL Server's Msg 155 for a word after <c>WAITFOR</c> that is
    /// neither <c>DELAY</c> nor <c>TIME</c> (probed 2026-10-02 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException WaitForOptionNotRecognized(string word) =>
        new($"'{word}' is not a recognized WAITFOR option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 8141 — an inline column-level CHECK constraint
    /// (i.e. one written next to a column definition rather than at the
    /// table level) references a column other than its owning column. Real
    /// SQL Server enforces a "one-column scope" rule on inline CHECKs:
    /// they may only reference the column they're attached to. Probe-confirmed
    /// against SQL Server 2025 (2026-05-11): Class 16, State 0, first-line
    /// wording verbatim, followed by Msg 1750 (probed 2026-10-01).
    /// </summary>
    internal static SimulatedSqlException InlineCheckReferencesAnotherColumn(string owningColumn, string tableName) =>
        ConstraintRefusedCompiling(new($"Column CHECK constraint for column '{owningColumn}' references another column, table '{tableName}'.", 8141, 16, 0));

    /// <summary>
    /// Mimics SQL Server's Msg 4701 — <c>TRUNCATE TABLE</c> against a name
    /// that doesn't resolve to a table. Distinct from <c>DROP TABLE</c>'s
    /// Msg 3701 and from generic INSERT/UPDATE/DELETE's Msg 208: TRUNCATE
    /// has its own error path. Probe-confirmed against SQL Server 2025
    /// (2026-05-11): Class 16, State 1, verbatim wording (the
    /// <c>"or you do not have permissions"</c> suffix is part of the
    /// real-server message and is preserved here).
    /// </summary>
    internal static SimulatedSqlException CannotTruncateObjectDoesNotExist(string name) =>
        new($"Cannot find the object \"{name}\" because it does not exist or you do not have permissions.", 4701, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4708 — <c>TRUNCATE TABLE</c> naming a view
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotTruncateNonTable(string name) =>
        new($"Could not truncate object '{name}' because it is not a table.", 4708, 16, 2);

    /// <summary>
    /// Mimics SQL Server's Msg 4909 — <c>ALTER TABLE</c> naming a view,
    /// spelled as written (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AlterTableNonTable(string name) =>
        new($"Cannot alter '{name}' because it is not a table.", 4909, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 214 — <c>sp_executesql</c>'s statement (state 2)
    /// or parameter-declaration (state 3) argument isn't a Unicode string: a
    /// <c>varchar</c>, a number, an untyped <c>NULL</c>. Raised when the call
    /// runs, attributed to <c>sp_executesql</c>. Probe-confirmed against SQL
    /// Server 2025 (2026-09-24; the attribution 2026-09-26).
    /// </summary>
    internal static SimulatedSqlException SpExecuteSqlArgumentNotUnicode(string parameterName, byte state)
    {
        var error = new SimulatedSqlException($"Procedure expects parameter '{parameterName}' of type 'ntext/nchar/nvarchar'.", 214, 16, state);
        error.Errors[0].Procedure = "sp_executesql";
        return error;
    }

    /// <summary>
    /// Mimics SQL Server's Msg 214 — fired by <c>STRING_SPLIT</c> when the
    /// separator argument is NULL, empty, or multi-character (probe-confirmed
    /// against SQL Server 2025: class 16 state 11, verbatim wording referring
    /// to the parameter as <c>'separator'</c> of type <c>nchar(1)/nvarchar(1)</c>).
    /// </summary>
    internal static SimulatedSqlException StringSplitSeparatorMustBeSingleChar() =>
        new("Procedure expects parameter 'separator' of type 'nchar(1)/nvarchar(1)'.", 214, 16, 11);

    /// <summary>
    /// Mimics SQL Server's Msg 4199 — fired by <c>STRING_SPLIT</c> when the
    /// optional third argument (<c>enable_ordinal</c>) is something other than
    /// 0 / 1 / NULL. Wording is verbatim from the probe; the message echoes
    /// both the offending value and the argument index.
    /// </summary>
    internal static SimulatedSqlException StringSplitInvalidEnableOrdinal(long value) =>
        new($"Argument value {value.ToString(System.Globalization.CultureInfo.InvariantCulture)} is invalid for argument 3 of string_split function.", 4199, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 321 — fired when a <c>WITH (...)</c> clause on
    /// a table / view / table-variable source (or after an UPDATE / DELETE
    /// target) names something that isn't a recognized table-hint keyword.
    /// Wording is verbatim from the probe (2026-05-14 against SQL Server
    /// 2025), including the surrounding double-quotes on the offending name.
    /// </summary>
    internal static SimulatedSqlException UnrecognizedTableHint(ReadOnlySpan<char> hintName, byte state = 1) =>
        new($"\"{new string(hintName)}\" is not a recognized table hints option.", 321, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 10715 — fired when an <c>OPTION (USE HINT(...))</c>
    /// clause names a string that isn't in <c>sys.dm_exec_valid_use_hints</c>.
    /// Wording verbatim from the probe (2026-07-16 against SQL Server 2025),
    /// including the single quotes on the offending name. Contrast the generic
    /// OPTION-clause Msg 102 the rest of the hint grammar raises: <c>USE HINT</c>
    /// is the one OPTION hint whose argument SQL Server validates by name.
    /// </summary>
    internal static SimulatedSqlException InvalidUseHint(string hintName) =>
        new($"'{hintName}' is not a valid hint.", 10715, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 8748: the third <c>enable_ordinal</c> argument
    /// to <c>STRING_SPLIT</c> isn't a parse-time constant (a variable or
    /// column reference was used). Wording probe-confirmed against SQL Server
    /// 2025.
    /// </summary>
    internal static SimulatedSqlException StringSplitEnableOrdinalMustBeConstant() =>
        new($"The enable_ordinal argument for string_split only supports constant values (not variables or columns).", 8748, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 5373 — fired by <c>GENERATE_SERIES</c> when the
    /// three argument types don't all match. Wording probe-confirmed against
    /// SQL Server 2025: the suffix lists the supported types verbatim
    /// (<c>tinyint, smallint, int, bigint, decimal and numeric</c>), at
    /// state 1 where start and stop differ and 2 where only the step does.
    /// </summary>
    internal static SimulatedSqlException GenerateSeriesArgsMustShareType(byte state) =>
        new("All the input parameters should be of the same type. Supported types are tinyint, smallint, int, bigint, decimal and numeric.", 5373, 16, state);

    /// <summary>
    /// Mimics SQL Server's Msg 4199 — fired by <c>GENERATE_SERIES</c> when the
    /// optional third argument (<c>step</c>) is zero. Same Msg-number as
    /// <see cref="StringSplitInvalidEnableOrdinal"/>; only the function name in
    /// the message differs (<c>generate_series</c> here). A constant one is
    /// refused as the batch compiles, at state 1
    /// (<paramref name="compiling"/>; probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException GenerateSeriesStepZero(bool compiling = false) =>
        new("Argument value 0 is invalid for argument 3 of generate_series function.", 4199, 16, compiling ? (byte)1 : (byte)2) { AbortsAsUnderXactAbort = !compiling };

    /// <summary>Msg 43202: an <c>AI_GENERATE_CHUNKS</c> size below 1, a NULL one being 0 (probed 2026-12-31 against SQL Server 2025 CU11).</summary>
    internal static SimulatedSqlException GenerateChunksInvalidSize(long size) =>
        new($"The value {size} is invalid for chunk_size. Value must be greater than 0.", 43202, 16, 1);

    /// <summary>Msg 43201: an <c>AI_GENERATE_CHUNKS</c> overlap outside 0 to 50 percent (probed 2026-12-31 against SQL Server 2025 CU11).</summary>
    internal static SimulatedSqlException GenerateChunksInvalidOverlap(long percent) =>
        new($"The value {percent} is invalid for overlap. Value must be between 0 and 50.", 43201, 16, 1);

    /// <summary>Msg 4199: an <c>AI_GENERATE_CHUNKS</c> <c>enable_chunk_set_id</c> neither 0 nor 1 (probed 2026-12-31 against SQL Server 2025 CU11).</summary>
    internal static SimulatedSqlException GenerateChunksInvalidSetId(int value) =>
        new($"Argument value {value} is invalid for argument 5 of AI_GENERATE_CHUNKS function.", 4199, 16, 4);

    /// <summary>
    /// Mimics SQL Server error 13618: an <c>AS JSON</c> modifier in an
    /// <c>OPENJSON ... WITH</c> column declaration appears on a column whose
    /// declared type isn't <c>nvarchar(max)</c>. Wording probe-confirmed
    /// against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException OpenJsonAsJsonRequiresNVarcharMax() =>
        new($"AS JSON option can be specified only for column of nvarchar(max) type in WITH clause.", 13618, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13544: <c>FOR SYSTEM_TIME</c> clause targeted a
    /// table that isn't system-versioned. Wording probe-confirmed against SQL
    /// Server 2025 — the qualified table name appears between single quotes,
    /// and real SQL Server pads temp-table names out to their internal
    /// suffix-extended form.
    /// </summary>
    internal static SimulatedSqlException ForSystemTimeRequiresVersionedTable(string qualifiedTableName, byte state = 2) =>
        new($"Temporal FOR SYSTEM_TIME clause can only be used with system-versioned tables. '{qualifiedTableName}' is not a system-versioned table.", 13544, 16, state);

    /// <summary>
    /// An <c>INSERT … EXEC</c> whose body's <c>SELECT</c> couldn't convert a
    /// row to the target's types, the error caught by a <c>TRY</c> in the body
    /// (or sent ahead of it): real ends the statement, writing nothing, with a
    /// DONE carrying the error bit and no error, which SqlClient reports as its
    /// own class-11 Msg 0 when the response carried no other error;
    /// <c>@@ERROR</c> reads 0 after it (probed 2026-10-17 against SQL Server
    /// 2025).
    /// </summary>
    /// <param name="afterReportedError">
    /// Whether the body sent an error of its own first, after which SqlClient
    /// raises nothing for the DONE, so an in-process consumer sees nothing.
    /// </param>
    internal static SimulatedSqlException InsertExecRowsRefused(bool afterReportedError)
    {
        var refused = new SimulatedSqlException(SevereErrorMessage, 0, 11, 0) { RaisedByClient = true, UnseenInProcess = afterReportedError };
        // SqlClient's own error names no line.
        refused.PreserveDiagnostics(0, procedure: null);
        return refused;
    }

    /// <summary>
    /// Mimics SQL Server error 3915: a <c>ROLLBACK</c> — to a save point too —
    /// in a body an <c>INSERT … EXEC</c> executes. Uncaught it ends the batch
    /// and rolls the transaction back; a <c>TRY</c> in the body that catches
    /// it leaves the transaction doomed (probed 2026-10-17 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException InsertExecRollback() =>
        new SimulatedSqlException("Cannot use the ROLLBACK statement within an INSERT-EXEC statement.", 3915, 16, 0).AbortingAsUnderXactAbort();

    /// <summary>
    /// Mimics SQL Server error 3916: a <c>COMMIT</c> in a body an <c>INSERT …
    /// EXEC</c> executes that would end a transaction the body didn't begin;
    /// it acts as Msg 3915 does (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InsertExecCommit() =>
        new SimulatedSqlException("Cannot use the COMMIT statement within an INSERT-EXEC statement unless BEGIN TRANSACTION is used first.", 3916, 16, 0).AbortingAsUnderXactAbort();

    /// <summary>
    /// Mimics SQL Server error 213 as raised by <c>INSERT … EXEC</c> when a
    /// result set produced by the executed procedure / dynamic batch has a
    /// column count that doesn't match the INSERT target's column list, raised
    /// by the statement of the body that produces it and acting as under
    /// <c>XACT_ABORT</c> whatever the option says (probed 2026-12-27).
    /// State 7 probe-confirmed against SQL Server 2025 (distinct from the
    /// OUTPUT INTO variant's State 1).
    /// </summary>
    internal static SimulatedSqlException InsertExecColumnCountMismatch() =>
        new SimulatedSqlException("Column name or number of supplied values does not match table definition.", 213, 16, 7).AbortingAsUnderXactAbort();

    /// <summary>
    /// Mimics SQL Server error 8164: an <c>INSERT … EXEC</c> executed a
    /// procedure / dynamic batch that itself contains an <c>INSERT … EXEC</c>.
    /// Wording and State 1 probe-confirmed against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException InsertExecCannotBeNested() =>
        new("An INSERT EXEC statement cannot be nested.", 8164, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 483: an <c>OUTPUT</c> clause combined with an
    /// <c>INSERT … EXEC</c> source. Wording and State 2 probe-confirmed
    /// against SQL Server 2025; real raises it compiling, so nothing after it
    /// in the batch runs.
    /// </summary>
    internal static SimulatedSqlException OutputClauseNotAllowedInInsertExec() =>
        new("The OUTPUT clause cannot be used in an INSERT...EXEC statement.", 483, 16, 2) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 9829: a <c>STRING_AGG</c> whose operand is a
    /// bounded (non-MAX) string type produced a concatenation exceeding 8000
    /// bytes. Real SQL Server raises this rather than truncating; a MAX-typed
    /// operand streams unbounded and never trips it. Wording and Level 16
    /// probe-confirmed against SQL Server 2025; the state is 1 for an
    /// <c>nvarchar</c> result and 0 for a <c>varchar</c> one (probed
    /// 2026-10-01).
    /// </summary>
    internal static SimulatedSqlException StringAggResultExceededLimit(bool national) =>
        new("STRING_AGG aggregation result exceeded the limit of 8000 bytes. Use LOB types to avoid result truncation.", 9829, 16, national ? (byte)1 : (byte)0);

    /// <summary>
    /// Mimics SQL Server error 11535: the executed module sent more result
    /// sets than its <c>WITH RESULT SETS</c> clause declared — including the
    /// <c>RESULT SETS NONE</c> form, which declares zero and so reports
    /// <c>"specified 0 result set(s)"</c>. Wording and State 1 probe-confirmed
    /// against SQL Server 2025; the sets that did match are streamed to the
    /// client before this fires.
    /// <para>Uncaught, it ends the batch and leaves a transaction open, as a
    /// <c>THROW</c> does, and a <c>TRY</c> catches it leaving the transaction
    /// committable — inside the module too, for the ones its statement
    /// raises (probed 2026-10-09 against SQL Server 2025).</para>
    /// </summary>
    internal static SimulatedSqlException ResultSetsTooManySent(int declaredCount) =>
        new($"EXECUTE statement failed because its WITH RESULT SETS clause specified {declaredCount} result set(s), and the statement tried to send more result sets than this.", 11535, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 11536: the executed module sent fewer result
    /// sets than its <c>WITH RESULT SETS</c> clause declared. Unlike the other
    /// result-set-contract errors this one is attributed to the <c>EXECUTE</c>
    /// statement itself rather than the module's producing statement
    /// (probe-confirmed: <c>ERROR_PROCEDURE()</c> reads NULL).
    /// <para>Uncaught, it ends the batch and leaves a transaction open, as a
    /// <c>THROW</c> does, and a <c>TRY</c> catches it leaving the transaction
    /// committable — inside the module too, for the ones its statement
    /// raises (probed 2026-10-09 against SQL Server 2025).</para>
    /// </summary>
    internal static SimulatedSqlException ResultSetsTooFewSent(int declaredCount, int sentCount) =>
        new($"EXECUTE statement failed because its WITH RESULT SETS clause specified {declaredCount} result set(s), but the statement only sent {sentCount} result set(s) at run time.", 11536, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 11537: a result set's column count doesn't
    /// match the count its <c>WITH RESULT SETS</c> definition declared. Note
    /// the wording asymmetry real uses — <c>"result set number N"</c> here
    /// versus <c>"result set #N"</c> in Msg 11538 / 11553.
    /// <para>Uncaught, it ends the batch and leaves a transaction open, as a
    /// <c>THROW</c> does, and a <c>TRY</c> catches it leaving the transaction
    /// committable — inside the module too, for the ones its statement
    /// raises (probed 2026-10-09 against SQL Server 2025).</para>
    /// </summary>
    internal static SimulatedSqlException ResultSetsColumnCountMismatch(int declaredCount, int setNumber, int sentCount) =>
        new($"EXECUTE statement failed because its WITH RESULT SETS clause specified {declaredCount} column(s) for result set number {setNumber}, but the statement sent {sentCount} column(s) at run time.", 11537, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 11538: a <c>WITH RESULT SETS</c> column
    /// declared a type the run-time column can't reach by implicit
    /// conversion. Both type names render bare (no length / precision
    /// decoration) — probe-confirmed: a <c>decimal(5,2)</c> declaration
    /// reports <c>'decimal'</c> and a <c>time(3)</c> run-time column reports
    /// <c>'time'</c>.
    /// <para>Uncaught, it ends the batch and leaves a transaction open, as a
    /// <c>THROW</c> does, and a <c>TRY</c> catches it leaving the transaction
    /// committable — inside the module too, for the ones its statement
    /// raises (probed 2026-10-09 against SQL Server 2025).</para>
    /// </summary>
    internal static SimulatedSqlException ResultSetsNoConversion(string declaredTypeName, int columnNumber, int setNumber, string runtimeTypeName) =>
        new($"EXECUTE statement failed because its WITH RESULT SETS clause specified type '{declaredTypeName}' for column #{columnNumber} in result set #{setNumber}, and the corresponding type sent at run time was '{runtimeTypeName}'; there is no conversion between the two types.", 11538, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 404: an <c>OUTPUT</c> clause names an
    /// <c>INSERTED</c> column of a view that the write can't produce — one
    /// reading a base table the statement isn't writing through a join view,
    /// or any column under an <c>INSTEAD OF UPDATE</c> trigger on the view.
    /// The column is named as the view defines it, lowercase <c>inserted</c>
    /// whatever the statement wrote (probed 2026-09-27 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException OutputColumnOfUnmodifiedBaseTable(string viewColumnName) =>
        new($"The column reference \"inserted.{viewColumnName}\" is not allowed because it refers to a base table that is not being modified in this statement.", 404, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 5316: a MERGE's target carries INSTEAD OF
    /// triggers for some of the actions its WHEN clauses perform but not all
    /// (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MergeInsteadOfTriggerOnSomeActions(string writtenTarget) =>
        new($"The target '{writtenTarget}' of the MERGE statement has an INSTEAD OF trigger on some, but not all, of the actions specified in the MERGE statement. In a MERGE statement, if any action has an enabled INSTEAD OF trigger on the target, then all actions must have enabled INSTEAD OF triggers.", 5316, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11533: <c>WITH RESULT SETS (AS OBJECT name)</c>
    /// named no table, view or table-valued function — echoed as written, and
    /// a three-part name is refused whatever it names. Real's wording opens
    /// with <c>Type</c> even though the clause names an object (probed
    /// 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ResultSetsInvalidObjectName(string writtenName) =>
        new($"Type '{writtenName}' is not a valid object name for result set definition.", 11533, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11534: <c>WITH RESULT SETS (AS TYPE name)</c>
    /// named no table type (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ResultSetsInvalidTableType(string writtenName) =>
        new($"Type '{writtenName}' is invalid or not a table type.", 11534, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11553: a <c>WITH RESULT SETS</c> column
    /// declared <c>NOT NULL</c> received a NULL at run time. Raised per row as
    /// the result set streams, so rows preceding the offending one reach the
    /// client.
    /// <para>Uncaught, it ends the batch and leaves a transaction open, as a
    /// <c>THROW</c> does, and a <c>TRY</c> catches it leaving the transaction
    /// committable — inside the module too, for the ones its statement
    /// raises (probed 2026-10-09 against SQL Server 2025).</para>
    /// </summary>
    internal static SimulatedSqlException ResultSetsNullInNonNullableColumn(int columnNumber, int setNumber) =>
        new($"EXECUTE statement failed because its WITH RESULT SETS clause specified a non-nullable type for column #{columnNumber} in result set #{setNumber}, and the corresponding value sent at run time was null.", 11553, 16, 1) { TerminatesBatch = true };
}
