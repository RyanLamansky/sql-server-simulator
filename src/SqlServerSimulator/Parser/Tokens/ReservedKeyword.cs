namespace SqlServerSimulator.Parser.Tokens;

internal sealed class ReservedKeyword(Keyword keyword, string command, int index, int length) : Token(command, index, length)
{
    public readonly Keyword Keyword = keyword;

    /// <summary>
    /// Whether an <c>ADD</c> opens <c>ADD SENSITIVITY CLASSIFICATION</c>, which
    /// follows another statement with no semicolon between as any does (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    public bool OpensSensitivityStatement
    {
        get
        {
            var rest = this.command.AsSpan(this.EndIndex).TrimStart();
            const string word = "SENSITIVITY";
            return rest.StartsWith(word, StringComparison.OrdinalIgnoreCase)
                && rest[word.Length..].TrimStart().StartsWith("CLASSIFICATION", StringComparison.OrdinalIgnoreCase);
        }
    }
}
