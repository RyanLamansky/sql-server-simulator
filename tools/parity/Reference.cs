using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace ParityRunner;

/// <summary>The real server answers are captured from, and what is never sent there.</summary>
internal static partial class Reference
{
    public static string Server() => new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SLT_SERVER")
        ?? throw new InvalidOperationException("Set SLT_SERVER to the reference server's connection string (see README.md)."))
    {
        Pooling = false,
        InitialCatalog = "",
    }.ConnectionString;

    /// <summary>
    /// A statement of <paramref name="sql"/> that would reach past the database
    /// it plays in and those it makes (<c>zz_own_…</c>) — permissions, logins,
    /// the server's settings, its files, another database — or null.
    /// </summary>
    public static string? Forbidden(string sql) => ForbiddenPattern().Match(sql) is { Success: true } match ? match.Value : null;

    [GeneratedRegex("""
        \b(grant|deny|revoke|revert|setuser|kill|shutdown|backup|restore|reconfigure|sp_configure|xp_\w+|sp_add\w+|sp_drop\w+|sp_change\w+|sp_grant\w+|sp_revoke\w+|sp_deny\w+|sp_password|bulk\s+insert|openrowset|opendatasource|exec(ute)?\s+as|alter\s+authorization)\b
        |\b(create|alter|drop)\s+(login|user|role|server|credential|endpoint|certificate|application|availability|resource|workload|event|trigger\s+\w+\s+on\s+all)\b
        |\b(create|alter|drop)\s+database\s+(?!audit|scoped|encryption|current\b|(if\s+exists\s+)?zz_own_)\S+
        |\buse\s+(?!hint|plan|zz_own_)\[?\w+
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex ForbiddenPattern();
}
