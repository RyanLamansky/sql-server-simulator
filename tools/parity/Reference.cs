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
    /// it plays in — permissions, logins, the server's settings, its files — or
    /// null.
    /// </summary>
    public static string? Forbidden(string sql) => ForbiddenPattern().Match(sql) is { Success: true } match ? match.Value : null;

    [GeneratedRegex("""
        \b(grant|deny|revoke|revert|setuser|kill|shutdown|backup|restore|reconfigure|sp_configure|xp_\w+|sp_add\w+|sp_drop\w+|sp_change\w+|sp_grant\w+|sp_revoke\w+|sp_deny\w+|sp_password|bulk\s+insert|openrowset|opendatasource|exec(ute)?\s+as|alter\s+authorization)\b
        |\b(create|alter|drop)\s+(login|user|role|server|credential|endpoint|certificate|application|availability|resource|workload|event|trigger\s+\w+\s+on\s+all)\b
        |\buse\s+\[?(master|msdb|model|tempdb)\b
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex ForbiddenPattern();
}
