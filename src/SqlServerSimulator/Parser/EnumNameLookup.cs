using System.Collections.Frozen;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Classifies a word against the member names of <typeparamref name="TEnum"/>,
/// ignoring case.
/// Every unquoted word is checked against the ~190 reserved keywords, and
/// <see cref="Enum.TryParse{TEnum}(ReadOnlySpan{char}, bool, out TEnum)"/>,
/// which compares the word to each name in turn, took 15–29% of a one-off
/// statement's time in a CPU profile.
/// It would also take a number for the member of that value, <c>@@1</c> for a
/// built-in.
/// </summary>
/// <remarks>
/// The member <c>_</c>, an enum's word for no keyword, is no word's match: a
/// lone underscore is an ordinary name.
/// </remarks>
internal static class EnumNameLookup<TEnum>
    where TEnum : struct, Enum
{
    private static readonly FrozenDictionary<string, TEnum>.AlternateLookup<ReadOnlySpan<char>> Names =
        Enum.GetNames<TEnum>()
            .Where(static name => name != "_")
            .ToFrozenDictionary(name => name, Enum.Parse<TEnum>, StringComparer.OrdinalIgnoreCase)
            .GetAlternateLookup<ReadOnlySpan<char>>();

    public static bool TryParse(ReadOnlySpan<char> name, out TEnum value) => Names.TryGetValue(name, out value);
}
