using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Resolves a type-reference position (CREATE TABLE column type, DECLARE
    /// <c>@v</c>, procedure / function / sequence parameter, ALTER TABLE
    /// ALTER COLUMN, OPENJSON column, sp_executesql parameter) to its
    /// concrete <see cref="SqlType"/> + max-length pair. Checks the per-
    /// database <see cref="Schema.AliasTypes"/> dictionary first; if the
    /// qualified name matches a registered <see cref="AliasType"/>, expands
    /// to its underlying type. Otherwise falls back to the built-in lookup
    /// in <see cref="SqlType.GetByName"/>.
    /// </summary>
    /// <param name="batch">The current per-batch context (carries the schema dict).</param>
    /// <param name="qualifiedTypeName">
    /// The 1- or 2-part dotted type reference parsed from source.
    /// </param>
    /// <param name="leafToken">
    /// The leaf <see cref="Name"/> token from <paramref name="qualifiedTypeName"/>
    /// — used as the input to <see cref="SqlType.GetByName"/> when the alias
    /// lookup misses. The leaf carries the line-number metadata
    /// <see cref="SqlType.GetByName"/> threads into Msg-1001/2716/etc.
    /// </param>
    /// <param name="declaredMaxLength">
    /// Length / precision parsed from the optional <c>(N[, S])</c> trailer
    /// at the consumer site. Non-null when the consumer wrote a width
    /// parameter — for alias-typed references, this raises Msg 2716
    /// verbatim (probe-confirmed against SQL Server 2025) since alias
    /// length is fixed at CREATE TYPE time.
    /// </param>
    /// <param name="declaredScale">
    /// Scale parsed from the optional <c>(N, S)</c> trailer. Like
    /// <paramref name="declaredMaxLength"/>, non-null on an alias reference
    /// raises Msg 2716.
    /// </param>
    /// <param name="index">
    /// 1-based column / parameter index for Msg 2715 / 2716 message
    /// composition (e.g. <c>"Column, parameter, or variable #N"</c>).
    /// </param>
    /// <param name="site">Where the spec is written; see <see cref="TypeSpecSite"/>.</param>
    /// <param name="columnName">
    /// Column / parameter / variable name for Msg 131 width-overflow
    /// composition. Null at sites that don't carry a name (CAST/CONVERT
    /// reach a different message path).
    /// </param>
    /// <returns>
    /// The resolved <see cref="SqlType"/> and its associated max-length (in
    /// bytes for varchar / varbinary, UCS-2 code units for nvarchar, or null
    /// for fixed-shape types); plus the alias's
    /// <see cref="AliasType.IsNullable"/> when the reference resolved to an
    /// alias, otherwise null. The third tuple element is the signal column
    /// declarations use to default their nullability from the alias when the
    /// column itself omits a <c>NULL</c> / <c>NOT NULL</c> marker — matches
    /// probe behavior against SQL Server 2025. The fourth is the alias
    /// itself, which a declared column or parameter keeps for the catalog.
    /// </returns>
    internal static (SqlType Type, int? MaxLength, bool? AliasNullable, AliasType? Alias) ResolveTypeReference(
        BatchContext batch,
        MultiPartName qualifiedTypeName,
        Name leafToken,
        int? declaredMaxLength,
        int? declaredScale,
        int index,
        TypeSpecSite site,
        string? columnName)
    {
        // A variable or parameter is named with its @, and a function's return
        // type empty.
        var namesVariable = columnName is { } written && (written.Length == 0 || written[0] == '@');
        if (!batch.TryResolveAliasType(qualifiedTypeName, out var alias))
        {
            // A built-in type's only qualifier is sys; real names any other
            // missing qualified type as written (probed 2026-09-24 against
            // SQL Server 2025).
            // A scale past the precision is refused as the spec parses, ahead
            // of the name's lookup, as SqlType.GetByName refuses it for a
            // 1-part name.
            void RefuseScalePastPrecision()
            {
                if (declaredScale is { } scale && declaredMaxLength is { } precision && scale > precision)
                {
                    throw site == TypeSpecSite.Column && columnName is not null
                        ? SimulatedSqlException.ColumnScaleOutOfRange(scale, columnName, precision)
                        : SimulatedSqlException.ScaleExceedsPrecision();
                }
            }

            if (qualifiedTypeName.Count > 1 && columnName is not null
                && !string.Equals(qualifiedTypeName.ImmediateQualifier, "sys", StringComparison.OrdinalIgnoreCase))
            {
                RefuseScalePastPrecision();
                throw namesVariable
                    ? SimulatedSqlException.CannotFindDataType(index, qualifiedTypeName.ToString(), columnName)
                    : SimulatedSqlException.CannotFindDataType(qualifiedTypeName.ToString(), index);
            }
            SqlType resolved;
            int? maxLength;
            try
            {
                (resolved, maxLength) = SqlType.GetByName(leafToken, declaredMaxLength, declaredScale, index, site, columnName);
            }
            catch (SimulatedSqlException error) when (namesVariable && error.Number == 2715)
            {
                throw SimulatedSqlException.CannotFindDataType(index, qualifiedTypeName.ToString(), columnName!);
            }
            // sysname is itself a system alias type declared NOT NULL, so a
            // column that doesn't say otherwise is NOT NULL (probed 2026-09-25
            // against SQL Server 2025, table variables included).
            return (namesVariable ? InDatabaseCollation(resolved, batch.CurrentDatabase) : resolved, maxLength, resolved is SystemNameSqlType ? false : null, null);
        }
        return declaredMaxLength is not null || declaredScale is not null
            ? throw SimulatedSqlException.CannotSpecifyColumnWidthOnAlias(
                $"{alias.Schema.Name}.{alias.Name}", index)
            : (namesVariable ? InDatabaseCollation(alias.UnderlyingType, batch.CurrentDatabase) : alias.UnderlyingType, alias.DeclaredMaxLength, alias.IsNullable, alias);
    }

    /// <summary>
    /// <paramref name="type"/> as a variable, a parameter or a function's
    /// result has it, a string one in <paramref name="database"/>'s collation
    /// (probed 2026-10-18 and 2026-12-27 against SQL Server 2025: in a
    /// <c>Latin1_General_CS_AS</c> database on a case-insensitive server all
    /// three compare and describe in that collation).
    /// </summary>
    internal static SqlType InDatabaseCollation(SqlType type, Database database) =>
        type.Collation is { } collation && !ReferenceEquals(collation, database.Collation) && type.Coercibility is Coercibility.CoercibleDefault or Coercibility.Implicit
            ? type.WithCollation(database.Collation, Coercibility.CoercibleDefault)
            : type;
}
