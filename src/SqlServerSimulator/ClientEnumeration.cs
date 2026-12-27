using System.Globalization;

namespace SqlServerSimulator;

/// <summary>SqlClient's refusals of an enumeration's value, worded as it words them and naming the enumeration as the argument.</summary>
internal static class ClientEnumeration
{
    /// <summary><paramref name="value"/>, or the refusal of one its enumeration doesn't define.</summary>
    public static T Defined<T>(T value)
        where T : struct, Enum => Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(typeof(T).Name, string.Create(CultureInfo.InvariantCulture, $"The {typeof(T).Name} enumeration value, {value:D}, is invalid."));

    /// <summary>The refusal of a value the enumeration defines and SqlClient has no use for.</summary>
    public static ArgumentOutOfRangeException NotSupported<T>(T value)
        where T : struct, Enum => new(typeof(T).Name, string.Create(CultureInfo.InvariantCulture, $"The {typeof(T).Name} enumeration value, {value:D}, is not supported by the .NET Framework SqlClient Data Provider."));
}
