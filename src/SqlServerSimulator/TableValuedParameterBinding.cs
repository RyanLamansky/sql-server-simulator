using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using System.Data;

namespace SqlServerSimulator;

/// <summary>
/// Binds the parameters of a command that carry a table, as
/// <c>SqlDbType.Structured</c> ones do: a <see cref="DataTable"/>, an
/// <see cref="IDataReader"/>, a sequence of <see cref="IDataRecord"/> (as an
/// <c>IEnumerable&lt;SqlDataRecord&gt;</c> is), what the TDS endpoint decoded,
/// or no value but a <see cref="SimulatedDbParameter.TypeName"/>, which is a
/// table of no rows. Each becomes a read-only table variable of its type.
/// Columns bind by position, whatever they are called. Behavior probed
/// 2026-12-27 against SQL Server 2025 with SqlClient.
/// </summary>
internal static class TableValuedParameterBinding
{
    /// <summary>Whether <paramref name="parameter"/> carries a table.</summary>
    public static bool CarriesTable(SimulatedDbParameter parameter) => parameter.Value switch
    {
        DataTable or IDataReader or TableValuedParameterData or IEnumerable<IDataRecord> => true,
        null => !string.IsNullOrEmpty(parameter.TypeName),
        _ => false,
    };

    /// <summary>Refuses what SqlClient refuses before it sends anything.</summary>
    public static void CheckAsClient(SimulatedDbParameter parameter, CommandType commandType)
    {
        if (parameter.Value is TableValuedParameterData)
            return;
        if (parameter.Value is DBNull && !string.IsNullOrEmpty(parameter.TypeName))
            throw new NotSupportedException($"DBNull value for parameter '{parameter.ParameterName}' is not supported. Table-valued parameters cannot be DBNull.");
        if (!CarriesTable(parameter))
            return;
        if (parameter.Direction != ParameterDirection.Input)
            throw new NotSupportedException($"ParameterDirection '{parameter.Direction}' specified for parameter '{parameter.ParameterName}' is not supported. Table-valued parameters only support ParameterDirection.Input.");
        // A procedure's own declaration says what an untyped one is.
        if (commandType != CommandType.StoredProcedure && string.IsNullOrEmpty(parameter.TypeName))
            throw new ArgumentException($"The table type parameter '{parameter.ParameterName}' must have a valid type name.");
    }

    /// <summary>
    /// Puts each table a text command carries in <paramref name="batch"/>'s
    /// <see cref="BatchContext.TableVariables"/>. A procedure's are bound to its
    /// parameters as it is called (<see cref="ForProcedure"/>).
    /// </summary>
    public static void Seed(BatchContext batch, SimulatedDbCommand command)
    {
        if (command.CommandType == CommandType.StoredProcedure)
            return;
        try
        {
            foreach (SimulatedDbParameter parameter in command.Parameters)
            {
                if (!CarriesTable(parameter))
                    continue;
                var typeName = TypeNameOf(parameter, command.Parameters);
                if (!batch.TryResolveTableType(typeName, out var type))
                    throw AtLineOne(SimulatedSqlException.CannotFindDataType(parameterIndex: 1, typeName.ToString(), parameter.ParameterName));
                var name = NameOf(parameter);
                batch.SetTableVariable(name, Bind(parameter, name, type, batch, calls: false));
            }
        }
        finally
        {
            // The Sch-S each type's name took, which no statement is there to
            // give back when the parameter or the text is refused.
            batch.ReleaseStatementSchemaLocks();
        }
    }

    /// <summary>
    /// The table <paramref name="parameter"/> carries, for the parameter
    /// <paramref name="declared"/> of <paramref name="procedure"/>, null for a
    /// name it doesn't have. A client may leave the type to that declaration,
    /// as SqlClient does a <see cref="SimulatedDbParameter.TypeName"/> not set.
    /// </summary>
    public static HeapTable ForProcedure(BatchContext batch, SimulatedDbParameter parameter, Procedure procedure, ProcedureParameter? declared)
    {
        var name = NameOf(parameter);
        if (declared is null)
            throw AtLineOne(SimulatedSqlException.ProcedureHasNoParameterNamed(procedure.Name, name));
        var typeName = string.IsNullOrEmpty(parameter.TypeName) ? (MultiPartName?)null : TypeNameOf(parameter, batch.Parser.Command.Parameters);
        TableType? named = null;
        if (typeName is { } given && !batch.TryResolveTableType(given, out named))
            throw AtLineOne(SimulatedSqlException.CannotFindDataType(parameterIndex: 1, given.ToString(), parameterName: null));
        if (declared.TableType is not { } type)
            throw AtLineOne(SimulatedSqlException.TableTypeClash("table type", SimulatedSqlException.FamilyRootName(declared.Type)));
        if (named is not null && !ReferenceEquals(named, type))
            throw AtLineOne(SimulatedSqlException.TableTypeClash($"{type.Schema.Name}.{type.Name}", $"{named.Schema.Name}.{named.Name}"));
        return Bind(parameter, name, type, batch, calls: true);
    }

    private static string NameOf(SimulatedDbParameter parameter) =>
        parameter.ParameterName.StartsWith('@') ? parameter.ParameterName[1..] : parameter.ParameterName;

    /// <summary>The type of a table as SqlClient declares it, each part of its name bracketed.</summary>
    public static string DeclaredType(SimulatedDbParameter parameter)
    {
        var name = Parsed(parameter.TypeName);
        return string.Join('.', Enumerable.Range(0, name.Count).Select(part => Simulation.QuoteName(name[part])));
    }

    private static MultiPartName Parsed(string typeName) =>
        Parser.Expressions.ObjectId.TryParseObjectName(typeName.Trim(), out var parsed) ? parsed : new MultiPartName(typeName.Trim());

    private static MultiPartName TypeNameOf(SimulatedDbParameter parameter, SimulatedDbParameterCollection among)
    {
        var name = Parsed(parameter.TypeName);
        return name.Count > 2 ? throw AtLineOne(SimulatedSqlException.TableTypeNamesDatabase(PositionOf(parameter, among), parameter.ParameterName)) : name;
    }

    // The number a client's parameter has in its request, which a return value
    // is no part of.
    /// <summary>
    /// The number <paramref name="parameter"/> has in the request SqlClient
    /// makes of <paramref name="command"/>: a text's follow it and the
    /// declarations, as <c>sp_executesql</c>'s arguments.
    /// </summary>
    public static int PlaceInRequest(SimulatedDbParameter parameter, SimulatedDbCommand command) =>
        PositionOf(parameter, command.Parameters) + (command.CommandType == CommandType.StoredProcedure ? 0 : 2);

    /// <summary><paramref name="parameter"/>'s name as SqlClient sends it.</summary>
    public static string SentName(SimulatedDbParameter parameter) =>
        parameter.ParameterName is { Length: > 0 } name && name[0] != '@' ? "@" + name : parameter.ParameterName;

    private static int PositionOf(SimulatedDbParameter parameter, SimulatedDbParameterCollection among)
    {
        var position = 1;
        foreach (SimulatedDbParameter other in among)
        {
            if (ReferenceEquals(other, parameter))
                break;
            if (other.Direction != ParameterDirection.ReturnValue)
                position++;
        }
        return position;
    }

    // What is refused before anything runs has no line of the client's text to name.
    private static SimulatedSqlException AtLineOne(SimulatedSqlException refused)
    {
        refused.PreserveDiagnostics(1, null);
        return refused;
    }

    private static HeapTable Bind(SimulatedDbParameter parameter, string name, TableType type, BatchContext batch, bool calls)
    {
        var table = type.Clone("@" + name, batch, isTableValuedParameter: true);
        try
        {
            Fill(parameter.SentTable, type, table, batch);
        }
        catch (SimulatedSqlException refused) when (refused.Number != 500)
        {
            // A procedure call it is refused to ends the transaction whatever
            // XACT_ABORT says, as a value of no float's does a text's (probed
            // 2026-12-27 against SQL Server 2025).
            var connection = batch.Connection;
            if (calls || refused.Number == 8043 || connection.XactAbort)
                connection.CurrentTransaction?.EndRollback();
            connection.LastErrorNumber = calls ? 8061 : refused.Number;
            throw SimulatedSqlException.TableValuedParameterRefused(refused, "@" + name, calls, terminates: !connection.XactAbort);
        }
        return table;
    }

    private static void Fill(TableValuedParameterData? sent, TableType type, HeapTable table, BatchContext batch)
    {
        if (sent is null || sent.IsNull)
            return;
        var number = 0;
        using var rows = sent.Rows.GetEnumerator();
        try
        {
            // A record that can't say is taken to leave a column that takes no
            // value to the server, for which real refuses any other.
            var defaulted = sent.Defaulted ?? Array.ConvertAll(type.Columns, TakesNoValue);
            RequireColumns(sent.Types, type, defaulted);
            // A column sent as the type it has takes its values as they are.
            var asSent = Array.ConvertAll(table.Columns, column => column is { MaxLength: null, XmlSchemaCollection: null, IsAnsiPaddingOff: false } ? column.Type : null);
            while (rows.MoveNext())
                Insert(rows.Current, defaulted, asSent, ++number, table, batch);
        }
        catch (SimulatedSqlException)
        {
            // What the client itself can't send comes before what the server
            // refuses, whichever row it is in.
            while (rows.MoveNext())
            {
            }
            throw;
        }
    }

    // Real settles the columns before it looks at any row: a column that takes
    // no value has to be one the client leaves to the server's default.
    private static void RequireColumns(SqlType?[] types, TableType type, bool[] defaulted)
    {
        var count = types.Length;
        if (count != type.Columns.Length)
            throw AtLineOne(SimulatedSqlException.TableValuedParameterColumnCountMismatch(count, type.Columns.Length));
        for (var i = 0; i < count; i++)
        {
            if (defaulted[i])
                continue;
            var column = type.Columns[i];
            if (TakesNoValue(column))
            {
                throw column.Identity is not null ? SimulatedSqlException.InsertIntoIdentityColumnNotAllowedOnTableVariables()
                    : column.Computed is not null ? SimulatedSqlException.ColumnCannotBeModified(column.Name)
                    : SimulatedSqlException.CannotInsertExplicitTimestamp();
            }
            if (types[i] is { } declared)
                AssignmentRules.RequireAssignable(declared, column.Type, sourceIsNumeric: true);
        }
    }

    private static bool TakesNoValue(HeapColumn column) => column.Identity is not null || column.Computed is not null || column.Type is RowVersionSqlType;

    private static SqlValue DefaultOf(HeapColumn column, BatchContext batch) =>
        column.Identity is not null ? Simulation.CoerceForIdentity(Simulation.GenerateIdentity(column), column)
        : column.Type is RowVersionSqlType ? SqlValue.FromRowVersion(batch.CurrentDatabase.AllocateRowVersion())
        : column.Default is { } written ? written.Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch)).CoerceTo(column.Type)
        : SqlValue.Null(column.Type);

    // Each value of the type the client declared its column with, and none for
    // a column it left to the default.
    private static void Insert(SqlValue[] values, bool[] defaulted, SqlType?[] asSent, int number, HeapTable table, BatchContext batch)
    {
        var row = new SqlValue[table.Columns.Length];
        for (var i = 0; i < row.Length; i++)
        {
            if (defaulted[i])
                continue;
            if (values[i].IsNotFinite)
                throw SimulatedSqlException.TableValuedParameterValueInvalid(number, i + 1, values[i].Type);
            // A NULL its column doesn't take comes before a value that doesn't
            // convert (probed 2026-12-30 against SQL Server 2025).
            if (values[i].IsNull && !table.Columns[i].Nullable)
                Simulation.EnforceNotNull(table, values);
        }
        for (var i = 0; i < row.Length; i++)
        {
            var column = table.Columns[i];
            row[i] = defaulted[i] ? DefaultOf(column, batch)
                : ReferenceEquals(values[i].Type, asSent[i]) ? values[i]
                : Simulation.CoerceForParameterRow(values[i], column, table, batch);
        }
        Simulation.InsertTableValuedParameterRow(table, row, batch);
    }
}
