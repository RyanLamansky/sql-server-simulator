using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Holds <see cref="EnumNameLookup{TEnum}"/> to every member name in three
/// spellings, and to nothing else: not a number, a list, a name with white
/// space, a letter that only folds onto an ASCII one, or the <c>_</c> that
/// stands for no keyword.
/// </summary>
[TestClass]
public sealed class EnumNameLookupTests
{
    private static readonly string[] NoNames =
    [
        "", "_", "0", "1", "+1", "-0", "007", " select", "select ", "select,from", "Add,All",
        "\u0131nsert", "\u017Felect", "SELECT\u0000", "selectx", "notakeywordx",
        "@@rowcount", "$action", "#temp", "a$b", "x_y", "\uFF33elect",
    ];

    private static void FindsItsNamesAlone<TEnum>()
        where TEnum : struct, Enum
    {
        foreach (var name in Enum.GetNames<TEnum>())
        {
            if (name == "_")
                continue;
            foreach (var spelling in (string[])[name, name.ToUpperInvariant(), name.ToLowerInvariant()])
            {
                IsTrue(EnumNameLookup<TEnum>.TryParse(spelling, out var value), spelling);
                AreEqual(Enum.Parse<TEnum>(name), value, spelling);
            }
            IsFalse(EnumNameLookup<TEnum>.TryParse(name + "_x", out _), name);
        }
        foreach (var input in NoNames)
        {
            IsFalse(EnumNameLookup<TEnum>.TryParse(input, out var value), $"'{input}'");
            AreEqual(default, value, $"'{input}'");
        }
    }

    [TestMethod]
    public void Keyword_IsFoundByItsNameAlone() => FindsItsNamesAlone<Keyword>();

    [TestMethod]
    public void ContextualKeyword_IsFoundByItsNameAlone() => FindsItsNamesAlone<ContextualKeyword>();

    [TestMethod]
    public void AtAtKeyword_IsFoundByItsNameAlone() => FindsItsNamesAlone<AtAtKeyword>();
}
