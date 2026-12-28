using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// ADD / DROP SENSITIVITY CLASSIFICATION, probed 2026-12-28 against SQL Server
// 2025.
partial class Simulation
{
    /// <summary>
    /// <c>ADD SENSITIVITY CLASSIFICATION TO [schema.]table.column [, …] WITH ( option [, …] )</c>,
    /// cursor on <c>ADD</c>: gives each column the classification, in place of
    /// any it had. The options are read before any column is looked for, and
    /// one column missing leaves them all as they were.
    /// </summary>
    private static void ParseAddSensitivityClassification(ParserContext context)
    {
        var names = ParseClassifiedColumns(context, "TO");
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var classification = ParseSensitivityOptions(context);
        if (context.Batch.IsSkipping)
            return;
        foreach (var (table, column) in ResolveClassifiedColumns(context.Batch, names))
        {
            RecordTableDdlUndo(context, table);
            column.Sensitivity = classification;
            context.Connection.Simulation.DeclaresSensitivity = true;
            RecordDdlEvent(context, "ADD_SENSITIVITY_CLASSIFICATION", GraphColumns.SchemaOf(context.CurrentDatabase, table)?.Name, table.Name, "TABLE");
        }
        context.Connection.Simulation.BumpSchemaVersion();
    }

    /// <summary>
    /// <c>DROP SENSITIVITY CLASSIFICATION FROM [schema.]table.column [, …]</c>,
    /// cursor on <c>DROP</c>; a column with none is no error.
    /// </summary>
    private static bool TryParseDropSensitivityClassification(ParserContext context)
    {
        if (!FollowedByWords(context, "SENSITIVITY", "CLASSIFICATION"))
            return false;
        var names = ParseClassifiedColumns(context, "FROM");
        if (context.Batch.IsSkipping)
            return true;
        foreach (var (table, column) in ResolveClassifiedColumns(context.Batch, names))
        {
            RecordTableDdlUndo(context, table);
            column.Sensitivity = null;
            RecordDdlEvent(context, "DROP_SENSITIVITY_CLASSIFICATION", GraphColumns.SchemaOf(context.CurrentDatabase, table)?.Name, table.Name, "TABLE");
        }
        context.Connection.Simulation.BumpSchemaVersion();
        return true;
    }

    /// <summary>The columns either statement names, cursor on its verb and left past the last of them.</summary>
    private static List<MultiPartName> ParseClassifiedColumns(ParserContext context, string preposition)
    {
        ExpectWord(context, "SENSITIVITY");
        ExpectWord(context, "CLASSIFICATION");
        ExpectWord(context, preposition);
        var names = new List<MultiPartName>();
        do
        {
            context.MoveNextRequired();
            names.Add(BatchContext.ParseObjectName(context));
            context.MoveNextOptional();
        }
        while (context.Token is Operator { Character: ',' });
        return names;
    }

    /// <summary>The parenthesized options, cursor on <c>WITH</c> and left past the closing parenthesis.</summary>
    private static SensitivityClassification ParseSensitivityOptions(ParserContext context)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var classification = new SensitivityClassification();
        do
        {
            if (context.GetNextRequired() is not UnquotedString option)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.GetNextRequired() is not Operator { Character: '=' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var value = context.GetNextRequired();
            var name = option.Value.ToUpperInvariant();
            if (name == "RANK")
            {
                if (classification.Rank is not null)
                    throw SimulatedSqlException.SensitivityOptionRepeated(name);
                classification.Rank = value switch
                {
                    Literal => throw SimulatedSqlException.SensitivityRankAsString(),
                    UnquotedString { Value: var rank } => SensitivityClassification.RankOf(rank) ?? throw SimulatedSqlException.SensitivityRankUnknown(),
                    _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                };
                continue;
            }

            if (name is not ("INFORMATION_TYPE" or "INFORMATION_TYPE_ID" or "LABEL" or "LABEL_ID"))
                throw SimulatedSqlException.SensitivityOptionUnknown(option.Value);
            if (value is ReservedKeyword)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (value is not Literal { Value: { IsNull: false } literal } || !SqlType.IsCollatedString(literal.Type))
                throw SimulatedSqlException.SensitivityOptionNotAString(name);
            var text = literal.AsString;
            if (text.Length == 0)
                throw SimulatedSqlException.SensitivityOptionEmpty(name);
            if (text.Length > 128)
                throw SimulatedSqlException.SensitivityOptionTooLong(name);
            ref var slot = ref classification.Label;
            switch (name)
            {
                case "INFORMATION_TYPE":
                    slot = ref classification.InformationType;
                    break;
                case "INFORMATION_TYPE_ID":
                    slot = ref classification.InformationTypeId;
                    break;
                case "LABEL_ID":
                    slot = ref classification.LabelId;
                    break;
            }
            if (slot is not null)
                throw SimulatedSqlException.SensitivityOptionRepeated(name);
            slot = text;
        }
        while (context.GetNextRequired() is Operator { Character: ',' });
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        return classification;
    }

    /// <summary>Finds and locks each named column, or refuses the first that can't be classified.</summary>
    private static List<(HeapTable Table, HeapColumn Column)> ResolveClassifiedColumns(BatchContext batch, List<MultiPartName> names)
    {
        var found = new List<(HeapTable, HeapColumn)>();
        foreach (var name in names)
        {
            if (name.Count == 1)
                throw SimulatedSqlException.SensitivityObjectNotSupported();
            if (name.Count > 3)
                throw SimulatedSqlException.SensitivityDatabaseNamed();
            var tableName = new MultiPartName(name[name.Count - 2]);
            if (name.Count == 3)
            {
                if (!batch.TryFindSchema(batch.CurrentDatabase, name[0], out _))
                    throw SimulatedSqlException.SensitivitySchemaNotFound(name[0]);
                tableName = new MultiPartName(name[0]).WithAddedPart(tableName.Leaf);
            }
            if (tableName.Leaf.StartsWith('#')
                || !PermissionEnforcement.HoldsDatabasePermission(batch, batch.CurrentDatabase, "ALTER ANY SENSITIVITY CLASSIFICATION")
                || !TryResolveTableToChange(batch, tableName, static _ => { }, out var table))
            {
                throw batch.TryResolveView(tableName, out _)
                    ? SimulatedSqlException.SensitivityObjectNotATable(tableName.Leaf)
                    : SimulatedSqlException.SensitivityTableNotFound(tableName.Leaf);
            }
            var column = Array.Find(table.Columns, candidate => batch.CurrentDatabase.Collation.Equals(candidate.Name, name.Leaf))
                ?? throw SimulatedSqlException.SensitivityColumnNotFound(name.Leaf, table.Name);
            if (column.Computed is not null)
                throw SimulatedSqlException.SensitivityOfComputedColumn(column.Name);
            if (table.IsHistoryTable)
                throw SimulatedSqlException.SensitivityOfHistoryTable();
            batch.CurrentDatabase.RejectWriteWhenReadOnly();
            found.Add((table, column));
        }
        return found;
    }
}

/// <summary>What <c>ADD SENSITIVITY CLASSIFICATION</c> says of a column, a <c>sys.sensitivity_classifications</c> row; shared by the columns one statement names and never changed.</summary>
internal sealed class SensitivityClassification : IEquatable<SensitivityClassification>
{
    // Assigned as the statement's options are read, and never after.
    public string? Label;
    public string? LabelId;
    public string? InformationType;
    public string? InformationTypeId;

    /// <summary>0 for <c>NONE</c> to 40 for <c>CRITICAL</c>, null where the statement gave none.</summary>
    public int? Rank;

    private static readonly string[] ranks = ["NONE", "LOW", "MEDIUM", "HIGH", "CRITICAL"];

    public static int? RankOf(string name) => Array.FindIndex(ranks, rank => BuiltInToken.Equals(rank, name)) is >= 0 and var at ? at * 10 : null;

    public string? RankName => this.Rank is { } rank ? ranks[rank / 10] : null;

    public bool Equals(SensitivityClassification? other) =>
        other is not null && this.Rank == other.Rank
        && (this.Label, this.LabelId, this.InformationType, this.InformationTypeId) == (other.Label, other.LabelId, other.InformationType, other.InformationTypeId);

    public override bool Equals(object? obj) => this.Equals(obj as SensitivityClassification);

    public override int GetHashCode() => HashCode.Combine(this.Label, this.LabelId, this.InformationType, this.InformationTypeId, this.Rank);

    /// <summary>The options as the statement takes them, for a script that classifies the column again.</summary>
    public string OptionsSql
    {
        get
        {
            var options = new List<string>();
            void Add(string name, string? value)
            {
                if (value is not null)
                    options.Add($"{name} = N'{value.Replace("'", "''", StringComparison.Ordinal)}'");
            }
            Add("LABEL", this.Label);
            Add("LABEL_ID", this.LabelId);
            Add("INFORMATION_TYPE", this.InformationType);
            Add("INFORMATION_TYPE_ID", this.InformationTypeId);
            if (this.RankName is { } rank)
                options.Add($"RANK = {rank}");
            return string.Join(", ", options);
        }
    }
}
