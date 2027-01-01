using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.FullText;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// CREATE, ALTER and DROP FULLTEXT STOPLIST, probed 2027-01-01 against SQL
// Server 2025 but for the permissions, which follow its documentation.
partial class Simulation
{
    /// <summary>
    /// Runs a <c>FULLTEXT</c> DDL statement, whose own errors end the batch
    /// whatever it was in — a procedure's caller's too — save for the one of a
    /// transaction (Msg 574), which ends the statement (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    private static bool RunFullTextStatement(ParserContext context, Func<ParserContext, bool> statement)
    {
        try
        {
            return statement(context);
        }
        catch (SimulatedSqlException error) when (!error.TerminatesBatch && error.Number is 1911 or 9938 or 9967 or (>= 7600 and < 7700) or (>= 30000 and < 30100))
        {
            throw error.EndingBatch();
        }
    }

    /// <summary>
    /// <c>CREATE FULLTEXT STOPLIST name [FROM {[database.]name | SYSTEM STOPLIST}]
    /// [AUTHORIZATION owner];</c>, cursor on <c>STOPLIST</c>.
    /// </summary>
    private static bool ParseCreateFullTextStoplist(ParserContext context)
    {
        var name = ParseStoplistName(context);
        // The system's word is no name for another, in brackets either.
        if (BuiltInToken.Equals(name, "SYSTEM"))
            throw SimulatedSqlException.SyntaxErrorNear(name, state: 1);
        var fromSystem = false;
        MultiPartName? source = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.From })
        {
            context.MoveNextRequired();
            if (context.Token is not Name sourceToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            if (IsFullTextWord(sourceToken, "SYSTEM") && IsFullTextWord(context.Token, "STOPLIST"))
            {
                fromSystem = true;
                context.MoveNextOptional();
            }
            else if (context.Token is Operator { Character: '.' })
            {
                if (context.GetNextRequired() is not Name leaf)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                source = new MultiPartName(sourceToken.Value).WithAddedPart(leaf.Value);
                context.MoveNextOptional();
            }
            else
            {
                source = new MultiPartName(sourceToken.Value);
            }
        }
        string? ownerName = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Authorization })
        {
            if (context.GetNextRequired() is not Name ownerToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            ownerName = ownerToken.Value;
            context.MoveNextOptional();
        }
        RequireStoplistTerminator(context, state: 1);

        var batch = context.Batch;
        if (batch.IsSkipping)
            return true;
        RejectFullTextDdlInTransaction(context, "CREATE FULLTEXT STOPLIST");
        var database = context.CurrentDatabase;
        database.RejectFullTextWriteWhenReadOnly(state: 100);
        if (!PermissionEnforcement.HasDatabasePermission(batch, database, Permission.CreateFullTextCatalog))
            throw SimulatedSqlException.FullTextUserDoesNotHavePermission();

        (int, string)[] words = [];
        if (fromSystem)
        {
            words = FullTextLanguage.SystemStopwords;
        }
        else if (source is { } from)
        {
            var home = database;
            if (from.ImmediateQualifier is { } databaseName && !context.Connection.Simulation.Databases.TryGetValue(databaseName, out home))
                throw SimulatedSqlException.NamedDatabaseMissing(databaseName, state: 4);
            words = home.FullTextStoplists.TryGetValue(from.Leaf, out var copied)
                && PermissionEnforcement.HoldsPermission(batch, home, Permission.References, PermissionChecker.ClassFulltextStoplist, copied.Id, 0)
                ? copied.Words
                : throw SimulatedSqlException.FullTextStoplistNotFound(from.Leaf, state: 10);
        }

        var ownerId = context.Connection.Security.Effective.DatabasePrincipalId;
        if (ownerName is not null)
        {
            ownerId = database.Principals.TryGetValue(ownerName, out var owner)
                ? owner.PrincipalId
                : throw SimulatedSqlException.FullTextOwnerNotFound(ownerName);
        }

        var id = LockNewSecurable(batch, database, PermissionChecker.ClassFulltextStoplist, database.AllocateFullTextStoplistId());
        if (!database.FullTextStoplists.TryAdd(name, new FullTextStoplist(id, name, ownerId, batch.CurrentStatement.UtcNow, words)))
            throw SimulatedSqlException.FullTextStoplistAlreadyExists(name);
        RecordDdlEvent(context, "CREATE_FULLTEXT_STOPLIST", schemaName: null, name, "FULLTEXT STOPLIST");
        return true;
    }

    /// <summary>
    /// <c>ALTER FULLTEXT STOPLIST name {ADD 'word' LANGUAGE n | DROP {'word'
    /// LANGUAGE n | ALL LANGUAGE n | ALL}};</c>, cursor on <c>STOPLIST</c>.
    /// </summary>
    private static bool ParseAlterFullTextStoplist(ParserContext context)
    {
        var name = ParseStoplistName(context);
        var adds = context.Token is ReservedKeyword { Keyword: Keyword.Add };
        if (!adds && context.Token is not ReservedKeyword { Keyword: Keyword.Drop })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        string? word = null;
        context.MoveNextRequired();
        switch (context.Token)
        {
            case Literal { Value: { IsNull: false } text } when SqlType.IsStringCategory(text.Type):
                word = text.AsString;
                if (word.Length > 64)
                    throw SimulatedSqlException.FullTextStopwordTooLong(word);
                break;
            case ReservedKeyword { Keyword: Keyword.All } when !adds:
                break;
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        int? lcid = null;
        if (IsFullTextWord(context.Token, "LANGUAGE"))
        {
            // A name, quoted or not, or a number, a number in quotes being a
            // name; settled as the batch compiles.
            lcid = context.GetNextRequired() switch
            {
                Numeric { Value: { IsNull: false } number } when SqlType.IsIntegerCategory(number.Type) => KnownLanguage(number),
                Literal { Value: { IsNull: false, Type: VarbinarySqlType } binary } => KnownLanguage(binary),
                Literal { Value: { IsNull: false } named } when SqlType.IsStringCategory(named.Type) => FullTextLanguage.NamedLcid(named.AsString),
                Name { Value: var languageName } => FullTextLanguage.NamedLcid(languageName),
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
            context.MoveNextOptional();
        }
        else if (word is not null)
        {
            throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        RequireStoplistTerminator(context, state: 2);

        var batch = context.Batch;
        if (batch.IsSkipping)
            return true;
        RejectFullTextDdlInTransaction(context, "ALTER FULLTEXT STOPLIST");
        var database = context.CurrentDatabase;
        database.RejectFullTextWriteWhenReadOnly(state: 101);
        var stoplist = ControlledStoplist(batch, database, name, state: 6);
        if (word?.Length == 0)
            throw SimulatedSqlException.FullTextStopwordEmpty();
        // Words compare by their code units (probed: 'Foo' beside 'FOO').
        var words = stoplist.Words;
        var held = word is not null && Array.Exists(words, entry => entry.Lcid == lcid && entry.Stopword == word);
        if (word is not null && held == adds)
        {
            throw adds
                ? SimulatedSqlException.FullTextStopwordAlreadyExists(stoplist.Name, word, lcid!.Value)
                : SimulatedSqlException.FullTextStopwordNotFound(stoplist.Name, word, lcid!.Value);
        }
        stoplist.Replace(
            adds ? [.. words, (lcid!.Value, word!)]
                : Array.FindAll(words, entry => (lcid is not null && entry.Lcid != lcid) || (word is not null && entry.Stopword != word)),
            batch.CurrentStatement.UtcNow);
        // A search whose condition is a literal was read under the old words.
        context.Connection.Simulation.BumpSchemaVersion();
        RecordDdlEvent(context, "ALTER_FULLTEXT_STOPLIST", schemaName: null, stoplist.Name, "FULLTEXT STOPLIST");
        return true;

        static int KnownLanguage(SqlValue value) =>
            value.CoerceTo(SqlType.Int32).AsInt32 is var number && FullTextLanguage.IsKnown(number) ? number : throw SimulatedSqlException.FullTextInvalidLocale();
    }

    /// <summary><c>DROP FULLTEXT STOPLIST name;</c>, cursor on <c>STOPLIST</c>. It takes no <c>IF EXISTS</c>.</summary>
    private static bool ParseDropFullTextStoplist(ParserContext context)
    {
        var name = ParseStoplistName(context);
        RequireStoplistTerminator(context, state: 3);

        var batch = context.Batch;
        if (batch.IsSkipping)
            return true;
        RejectFullTextDdlInTransaction(context, "DROP FULLTEXT STOPLIST");
        var database = context.CurrentDatabase;
        database.RejectFullTextWriteWhenReadOnly(state: 102);
        var stoplist = ControlledStoplist(batch, database, name, state: 8);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                if (ReferenceEquals(table.FullTextIndex?.Stoplist, stoplist))
                    throw SimulatedSqlException.FullTextStoplistInUse(stoplist.Name);
            }
        }
        _ = database.FullTextStoplists.TryRemove(name, out _);
        DropSecurablePermissions(context, database, PermissionChecker.ClassFulltextStoplist, stoplist.Id);
        RecordDdlEvent(context, "DROP_FULLTEXT_STOPLIST", schemaName: null, stoplist.Name, "FULLTEXT STOPLIST");
        return true;
    }

    /// <summary>The name after <c>STOPLIST</c>, which takes no qualifier; the cursor ends past it.</summary>
    private static string ParseStoplistName(ParserContext context)
    {
        if (context.GetNextRequired() is ReservedKeyword keyword)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword);
        if (context.Token is not Name name)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        return name.Value;
    }

    /// <summary>
    /// A stoplist statement ends in a <c>;</c>: another statement or nothing
    /// behind it is Msg 10736 and any other word a syntax error.
    /// </summary>
    private static void RequireStoplistTerminator(ParserContext context, byte state)
    {
        switch (context.Token)
        {
            case Operator { Character: ';' }:
                return;
            case null:
                throw SimulatedSqlException.FullTextStoplistUnterminated(state);
            case ReservedKeyword { Keyword: Keyword.All or Keyword.Authorization or Keyword.From or Keyword.On } keyword:
                throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword);
            case ReservedKeyword:
                throw SimulatedSqlException.FullTextStoplistUnterminated(state);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// The stoplist a change names, which takes <c>CONTROL</c> of it or
    /// <c>ALTER ANY FULLTEXT CATALOG</c> in the database; without, it is
    /// missing as one that isn't there is.
    /// </summary>
    private static FullTextStoplist ControlledStoplist(BatchContext batch, Database database, string name, byte state) =>
        database.FullTextStoplists.TryGetValue(name, out var stoplist)
        && (PermissionEnforcement.HasDatabasePermission(batch, database, Permission.AlterAnyFullTextCatalog)
            || PermissionEnforcement.HoldsPermission(batch, database, Permission.Control, PermissionChecker.ClassFulltextStoplist, stoplist.Id, 0))
            ? stoplist
            : throw SimulatedSqlException.FullTextStoplistNotFound(name, state);

    /// <summary>The stoplist a full-text index names, which takes <c>REFERENCES</c> on it; null for none named.</summary>
    private static FullTextStoplist? ReferencedStoplist(ParserContext context, string? name, byte state) =>
        name is null ? null
        : context.CurrentDatabase.FullTextStoplists.TryGetValue(name, out var stoplist)
            && PermissionEnforcement.HoldsPermission(context.Batch, context.CurrentDatabase, Permission.References, PermissionChecker.ClassFulltextStoplist, stoplist.Id, 0)
            ? stoplist
            : throw SimulatedSqlException.FullTextStoplistNotFound(name, state);
}
