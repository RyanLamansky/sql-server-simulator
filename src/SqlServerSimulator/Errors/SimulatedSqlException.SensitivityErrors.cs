namespace SqlServerSimulator;

// ADD / DROP SENSITIVITY CLASSIFICATION's refusals, probed 2026-12-28 against
// SQL Server 2025, save those whose wording alone comes from sys.messages.
partial class SimulatedSqlException
{
    /// <summary>Msg 16101: an option the statement doesn't have, as written.</summary>
    internal static SimulatedSqlException SensitivityOptionUnknown(string option) =>
        new($"Option '{option}' is not supported for sensitivity classification.", 16101, 16, 1);

    /// <summary>Msg 16103: a name of one part, which names no column.</summary>
    internal static SimulatedSqlException SensitivityObjectNotSupported() =>
        new("Sensitivity classification is not supported for the specified object.", 16103, 16, 1);

    /// <summary>Msg 16104: an option given twice.</summary>
    internal static SimulatedSqlException SensitivityOptionRepeated(string option) =>
        new($"Sensitivity classification option '{option}' was repeated.", 16104, 16, 1);

    /// <summary>Msg 16105: a text over 128 characters.</summary>
    internal static SimulatedSqlException SensitivityOptionTooLong(string option) =>
        new($"Option '{option}' is too long (max 128 chars).", 16105, 16, 1);

    /// <summary>Msg 16106: an empty text.</summary>
    internal static SimulatedSqlException SensitivityOptionEmpty(string option) =>
        new($"Option '{option}' is empty.", 16106, 16, 1);

    /// <summary>Msg 16107: a schema that doesn't exist.</summary>
    internal static SimulatedSqlException SensitivitySchemaNotFound(string schema) =>
        new($"Schema '{schema}' was not found or you do not have permission to access it.", 16107, 16, 1);

    /// <summary>Msg 16108: a table that doesn't exist or is temporary, or a caller without the permission.</summary>
    internal static SimulatedSqlException SensitivityTableNotFound(string table) =>
        new($"Table '{table}' was not found or you do not have permission to access it.", 16108, 16, 1);

    /// <summary>Msg 16109: a column the table doesn't have.</summary>
    internal static SimulatedSqlException SensitivityColumnNotFound(string column, string table) =>
        new($"Column '{column}' was not found in table '{table}' or you do not have permission to access it.", 16109, 16, 1);

    /// <summary>Msg 16110: a name with a database part.</summary>
    internal static SimulatedSqlException SensitivityDatabaseNamed() =>
        new("Specification of database part of object name is not supported.", 16110, 16, 1);

    /// <summary>Msg 16111: a computed column.</summary>
    internal static SimulatedSqlException SensitivityOfComputedColumn(string column) =>
        new($"Sensitivity classification operations cannot be used on computed column '{column}'.", 16111, 16, 1);

    /// <summary>Msg 16112: a temporal table's history.</summary>
    internal static SimulatedSqlException SensitivityOfHistoryTable() =>
        new("Sensitivity classifications cannot be added to a history table directly.", 16112, 16, 1);

    /// <summary>Msg 16113: a quoted rank.</summary>
    internal static SimulatedSqlException SensitivityRankAsString() =>
        new("Sensitivity rank must not be provided as string.", 16113, 16, 1);

    /// <summary>Msg 16114: a rank there isn't.</summary>
    internal static SimulatedSqlException SensitivityRankUnknown() =>
        new("Sensitivity rank must be one of the following: NONE, LOW, MEDIUM, HIGH, CRITICAL.", 16114, 16, 1);

    /// <summary>Msg 16115: a text option given something else.</summary>
    internal static SimulatedSqlException SensitivityOptionNotAString(string option) =>
        new($"'{option}' option's value must be provided as string.", 16115, 16, 1);

    /// <summary>Msg 16116: a view's column.</summary>
    internal static SimulatedSqlException SensitivityObjectNotATable(string name) =>
        new($"Object '{name}' is not a table.", 16116, 16, 1);
}
