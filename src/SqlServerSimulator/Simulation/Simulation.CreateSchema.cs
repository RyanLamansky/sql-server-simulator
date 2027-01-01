using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>CREATE SCHEMA [&lt;name&gt;] [AUTHORIZATION &lt;owner&gt;]
    /// [&lt;schema_element&gt; …]</c>. Adds a fresh entry to
    /// <see cref="Database.Schemas"/>; subsequent two-part references like
    /// <c>SELECT * FROM &lt;name&gt;.t</c> route through it. The dispatcher
    /// reaches this from <see cref="TryParseCreate"/>'s <c>SCHEMA</c> branch;
    /// cursor on entry is the <c>SCHEMA</c> keyword.
    /// </summary>
    /// <remarks>
    /// <para>Probe-confirmed against SQL Server 2025:</para>
    /// <list type="bullet">
    /// <item>Duplicate name (case-insensitive) → <strong>Msg 2714</strong>
    /// (<c>"There is already an object named '&lt;n&gt;' in the
    /// database."</c>) — same factory as duplicate CREATE TABLE; SQL Server
    /// shares the namespace.</item>
    /// <item>Built-in / reserved names (<c>dbo</c>, <c>sys</c>,
    /// <c>INFORMATION_SCHEMA</c>) → <strong>Msg 2760</strong>
    /// (<c>"The specified schema name \"&lt;n&gt;\" either does not exist or
    /// you do not have permission to use it."</c>). The wording is quirky on
    /// a CREATE — real SQL Server resolves the principal first, and these
    /// schemas exist tied to system principals the caller can't write to. The
    /// simulator rejects all three uniformly.</item>
    /// <item><c>AUTHORIZATION</c> names the schema's owner, which
    /// <c>sys.schemas.principal_id</c> projects and which the principal DDL
    /// then refuses to drop out from under (<strong>Msg 15138</strong>). Any
    /// database principal will do, roles included; one the database doesn't
    /// carry is <strong>Msg 15151</strong>'s user variant. Written without a
    /// schema name the clause supplies one — <c>CREATE SCHEMA AUTHORIZATION
    /// dbo</c> creates a schema called <c>dbo</c>, which is then Msg 2760.</item>
    /// <item>Every failure inside the statement carries a trailing
    /// <strong>Msg 2759</strong>, and the statement is atomic: an element that
    /// raises leaves neither the schema nor its earlier elements behind.</item>
    /// </list>
    /// <para>
    /// The <c>&lt;schema_element&gt;</c> list is part of the statement rather
    /// than a run of trailing statements, and its point is the name scope:
    /// <b>an unqualified name inside an element resolves to the schema being
    /// created</b>, so <c>CREATE SCHEMA s CREATE TABLE t (…) GRANT SELECT ON t
    /// TO u</c> creates <c>s.t</c> and grants on <c>s.t</c> (probe-confirmed,
    /// including a sibling element's FOREIGN KEY and a view body resolving
    /// there). An explicit qualifier still wins. Real's element grammar admits
    /// <c>CREATE TABLE</c>, <c>CREATE VIEW</c>, <c>GRANT</c>, <c>REVOKE</c> and
    /// <c>DENY</c> and nothing else — probe-confirmed that <c>CREATE
    /// PROCEDURE</c> / <c>FUNCTION</c> is Msg 156, <c>CREATE TYPE</c> Msg 102
    /// and <c>CREATE INDEX</c> Msg 1018.
    /// </para>
    /// </remarks>
    private bool TryParseCreateSchema(ParserContext context)
    {
        if (IsMisplacedModule(context.Batch))
            throw MisplacedModule(context, "CREATE SCHEMA");

        context.MoveNextRequired();
        string? schemaName = null;
        if (context.Token is Name schemaNameToken)
        {
            schemaName = schemaNameToken.Value;
            context.MoveNextOptional();
        }

        string? ownerName = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Authorization })
        {
            if (context.GetNextRequired() is not Name ownerToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            ownerName = ownerToken.Value;
            context.MoveNextOptional();
        }

        // Neither a name nor an AUTHORIZATION clause means this wasn't a
        // CREATE SCHEMA at all; hand the token back to the dispatcher.
        if (schemaName is null && ownerName is null)
            return false;
        try
        {
            // `CREATE SCHEMA AUTHORIZATION <owner>` creates no schema and
            // checks no owner: its elements are created as they would be
            // outside one (probed 2026-10-21 against SQL Server 2025: the
            // schema count is unchanged, a missing user raises nothing, and
            // `CREATE TABLE t` inside it lands in dbo).
            _ = schemaName is null
                ? this.ParseSchemaElements(context, elementScope: null)
                : this.CreateSchemaBody(context, schemaName, ownerName);
        }
        catch (SimulatedSqlException exception) when (!context.Batch.IsSkipping || exception.Class != 15)
        {
            // A syntax error the batch's parse walk meets stands alone; a
            // binder error it meets, an element view's included, takes the
            // Msg 2759 (probed 2026-09-30 against SQL Server 2025). Its elements
            // are part of it, and don't run without it (probed 2026-12-27).
            if (!context.Batch.IsSkipping)
            {
                while (context.Token is not null)
                    context.MoveNextOptional();
            }
            var failed = SimulatedSqlException.Aggregate([exception, SimulatedSqlException.CreateSchemaFailed()]);
            throw exception.AbortsAsUnderXactAbort ? failed.AbortingAsUnderXactAbort() : failed;
        }

        // CREATE SCHEMA is its batch's only statement: a `;` ends the element
        // list, and whatever follows is a syntax error at its first token —
        // raised on the batch's parse walk, so nothing runs and no Msg 2759
        // follows (probed 2026-09-26 against SQL Server 2025).
        while (context.Token is Operator { Character: ';' })
            context.MoveNextOptional();
        if (context.Token is { } trailing)
        {
            throw trailing is ReservedKeyword keyword
                ? SimulatedSqlException.SyntaxErrorNearKeyword(keyword)
                : SimulatedSqlException.SyntaxErrorNear(trailing);
        }
        return true;
    }

    /// <summary>
    /// The part of <c>CREATE SCHEMA</c> whose every failure earns the trailing
    /// Msg 2759: the permission gate, the name checks, the owner binding and
    /// the element list. Rolls the schema back out of
    /// <see cref="Database.Schemas"/> when an element raises, so the statement
    /// is all-or-nothing as on real.
    /// </summary>
    private bool CreateSchemaBody(ParserContext context, string schemaName, string? ownerName)
    {
        if (context.Batch.IsSkipping)
        {
            var previous = context.Batch.SchemaCompiledUncreated;
            context.Batch.SchemaCompiledUncreated = schemaName;
            try
            {
                return this.ParseSchemaElements(context, elementScope: null);
            }
            finally
            {
                context.Batch.SchemaCompiledUncreated = previous;
            }
        }

        context.CurrentDatabase.RejectWriteWhenReadOnly();

        // CREATE SCHEMA (under ALTER ANY SCHEMA) — Msg 15247 without it.
        if (!PermissionEnforcement.HoldsDatabasePermission(context.Batch, context.CurrentDatabase, "CREATE SCHEMA"))
            throw SimulatedSqlException.UserDoesNotHavePermission();

        // Built-ins: dbo lives in every database; sys / INFORMATION_SCHEMA are
        // server-owned. Real SQL Server raises Msg 2760 on each — replicated.
        if (IsReservedSchemaName(context.CurrentDatabase.Collation, schemaName))
            throw SimulatedSqlException.SpecifiedSchemaNameDoesNotExist(schemaName, terminatesBatch: false);

        // A schema belongs to the principal that creates it unless
        // AUTHORIZATION names another — one the creator must be able to act as
        // (probed 2026-10-04 against SQL Server 2025: Msg 15151 naming the
        // user otherwise).
        var ownerPrincipalId = context.Connection.Security.Effective.DatabasePrincipalId;
        LockOwner(context.Batch, context.CurrentDatabase, ownerName);
        if (ownerName is not null)
        {
            if (!TryTakePrincipal(context.Batch, context.CurrentDatabase, ownerName, out var owner)
                || !PermissionEnforcement.MayActAs(context.Batch, context.CurrentDatabase, owner.PrincipalId))
            {
                throw SimulatedSqlException.CannotFindUser(ownerName);
            }
            ownerPrincipalId = owner.PrincipalId;
        }

        if (LockSchema(context.Batch, context.CurrentDatabase, schemaName, namesChange: true, out _))
            throw SimulatedSqlException.NameTakenEndingOnlyStatement(schemaName, state: 6);
        var schema = new Schema(context.CurrentDatabase, schemaName, LockNewSecurable(context.Batch, context.CurrentDatabase, PermissionChecker.ClassSchema, context.CurrentDatabase.AllocateSchemaId()))
        {
            PrincipalId = ownerPrincipalId,
        };
        context.Batch.LockSecurity(context.CurrentDatabase.SecurityLocks, new(SecurityThing.Schema, schema.SchemaId), LockMode.Exclusive);
        if (!context.CurrentDatabase.Schemas.TryAdd(schemaName, schema))
            throw SimulatedSqlException.NameTakenEndingOnlyStatement(schemaName, state: 6);

        // What the elements before a failing one did — a GRANT's rows, a
        // foreign key's place in the table it references — goes with the schema.
        var began = new DdlUndoMark(context.Batch);
        try
        {
            _ = this.ParseSchemaElements(context, schemaName);
        }
        catch
        {
            began.Undo();
            _ = context.CurrentDatabase.Schemas.TryRemove(schemaName, out _);
            throw;
        }

        // Logged after the elements, so a rollback removes them first and
        // the schema last.
        RecordSlotUndo<Schema>(context, context.CurrentDatabase.Schemas, schemaName, null);

        // Real reports the new schema as both SchemaName and ObjectName, and
        // its owner after ObjectType (probed 2026-10-19 against SQL Server 2025).
        string? eventOwnerName = null;
        if (context.CurrentDatabase.Schemas.TryGetValue(schemaName, out var createdSchema))
        {
            ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectCreated, context.CurrentDatabase, createdSchema.SchemaId, "SC", 0, createdSchema.Name);
            eventOwnerName = Ownership.PrincipalName(context.CurrentDatabase, createdSchema.PrincipalId);
        }
        RecordDdlEvent(context, "CREATE_SCHEMA", schemaName, schemaName, "SCHEMA", ownerName: eventOwnerName);
        return true;
    }

    /// <summary>
    /// Walks the trailing <c>&lt;schema_element&gt;</c> list, binding each
    /// element with <paramref name="elementScope"/> installed as the default
    /// schema so unqualified names land in the schema being created. Returns
    /// true unconditionally — the caller's own return value.
    /// </summary>
    private bool ParseSchemaElements(ParserContext context, string? elementScope)
    {
        var previousScope = context.Batch.CreateSchemaElementScope;
        context.Batch.CreateSchemaElementScope = elementScope ?? previousScope ?? Database.DefaultSchemaName;
        try
        {
            while (context.Token is ReservedKeyword { Keyword: var verb }
                && verb is Keyword.Create or Keyword.Grant or Keyword.Revoke or Keyword.Deny)
            {
                var parsed = verb switch
                {
                    Keyword.Create => this.ParseSchemaCreateElement(context),
                    Keyword.Grant => TryParseGrantRevokeDeny(context, PermissionStatementKind.Grant),
                    Keyword.Revoke => TryParseGrantRevokeDeny(context, PermissionStatementKind.Revoke),
                    _ => TryParseGrantRevokeDeny(context, PermissionStatementKind.Deny),
                };
                if (!parsed)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                if (context.Token is Operator { Character: ';' })
                    break;
            }
        }
        finally
        {
            context.Batch.CreateSchemaElementScope = previousScope;
        }

        return true;
    }

    /// <summary>
    /// Dispatches one <c>CREATE</c>-shaped schema element. Only <c>TABLE</c>
    /// and <c>VIEW</c> are on real's element grammar; the near misses each
    /// carry their own probed refusal.
    /// </summary>
    private bool ParseSchemaCreateElement(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var kind = context.GetNextRequired();
        if (kind is ReservedKeyword { Keyword: Keyword.Table or Keyword.View or Keyword.Index })
            context.RestoreCheckpoint(checkpoint);
        // A refusal stands on the word after CREATE, where real's parser
        // resumes, so `create schema s1 create schema s2` reports no Msg 111
        // for the second (probed 2026-10-19 against SQL Server 2025).
        return kind switch
        {
            ReservedKeyword { Keyword: Keyword.Table or Keyword.View } => this.TryParseCreate(context),
            ReservedKeyword { Keyword: Keyword.Index } index => throw SimulatedSqlException.TableHintNeedsWithKeyword(index.Source),
            ReservedKeyword keyword => throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword),
            _ => throw SimulatedSqlException.SyntaxErrorNear(kind),
        };
    }

    /// <summary>
    /// True when <paramref name="schemaName"/> matches one of the reserved
    /// built-in schema names (<c>dbo</c>, <c>sys</c>,
    /// <c>INFORMATION_SCHEMA</c>) under <paramref name="collation"/>. Real
    /// SQL Server's check follows the database collation
    /// (probe-confirmed 2026-05-21 against a CS database: <c>CREATE SCHEMA
    /// DBO</c> succeeds because <c>DBO</c> doesn't case-equal the reserved
    /// <c>dbo</c>).
    /// </summary>
    private static bool IsReservedSchemaName(Collation collation, string schemaName) =>
        collation.Equals(schemaName, "dbo")
        || collation.Equals(schemaName, "sys")
        || collation.Equals(schemaName, "INFORMATION_SCHEMA");
}
