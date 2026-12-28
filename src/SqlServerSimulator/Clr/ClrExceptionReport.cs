using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;

namespace SqlServerSimulator.Clr;

/// <summary>
/// Renders an exception a CLR routine threw the way the server's host writes
/// it into Msg 6522 / 6260 (probed 2026-09-28 against SQL Server 2025):
/// <c>type: message</c>, then the type alone, then one <c>   at …</c> line per
/// stack frame, every line CRLF-ended. Only the frames a routine author can
/// see are kept — the routine's own assembly and the public members of the
/// <c>Microsoft.SqlServer.Server</c> surface — so the reflection plumbing that
/// invoked the routine never shows, as the server's hosting frames never do.
/// </summary>
/// <remarks>
/// The optimizing JIT turns a routine's last call into a tail call, which
/// takes the routine's own frame off the stack — so a routine ending in
/// <c>SqlContext.Pipe.Send(…)</c> that throws would report the pipe's frame
/// alone, where the server always shows the routine's method last. The report
/// restores that last frame from the method the simulator invoked; a frame a
/// tail call took from between the two can't be recovered.
/// </remarks>
internal static partial class ClrExceptionReport
{
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:RequiresUnreferencedCode",
        Justification = "The frames kept belong to assemblies registered from bytes at run time or to the embedded Microsoft.SqlServer.Server build, neither in the application's static closure; a frame whose method metadata is gone is simply skipped.")]
    public static string Describe(Exception exception, MethodBase? invoked)
    {
        var type = exception.GetType().FullName;
        var kept = new List<MethodBase>();
        var unboxing = false;
        foreach (var frame in new StackTrace(exception, fNeedFileInfo: false).GetFrames())
        {
            if (frame.GetMethod() is not { } method)
                continue;
            if (IsAuthorVisible(method))
                kept.Add(method);
            else
                unboxing |= method.Name.StartsWith("Unbox", StringComparison.Ordinal);
        }

        if (invoked is not null && (kept.Count == 0 || kept[^1] != invoked))
            kept.Add(invoked);
        var frames = new StringBuilder();
        foreach (var method in kept)
            _ = frames.Append("   at ").Append(Render(method)).Append("\r\n");
        return Describe(type!, MessageOf(exception, unboxing), frames.ToString());
    }

    /// <summary>
    /// The report for an exception the server's own marshalling raises, which
    /// has no managed stack of the routine's to read.
    /// </summary>
    public static string Describe(string typeName, string message, string frames) =>
        $"{typeName}: {message}\r\n{typeName}: \r\n{frames}";

    /// <summary>
    /// The report for the truncation the server's marshalling raises when a
    /// return value or output parameter is longer than its declared T-SQL
    /// type, sized in bytes; <paramref name="frame"/> is one of
    /// <see cref="FromString"/>, <see cref="FromChars"/>,
    /// <see cref="FromBytes"/> and <see cref="FromSqlBinary"/>, by what the
    /// routine handed back.
    /// </summary>
    public static string Truncation(int bytes, int limit, string frame) => Describe(
        "System.Data.SqlServer.TruncationException",
        $"Trying to convert return value or output parameter of size {bytes} bytes to a T-SQL type with a smaller size limit of {limit} bytes.",
        $"   at System.Data.SqlServer.Internal.CXVariantBase.{frame}\r\n");

    public const string FromString = "StringToWSTR(String pstrValue, Int64 cbMaxLength, Int32 iOffset, EPadding ePad)";
    public const string FromChars = "RgCharToWSTR(Char[] rgChar, Int64 cwchSize, Int64 cbMaxLength, Int32 iOffset, EPadding ePad)";
    public const string FromBytes = "RgByteToSSBytes(Byte[] rgbValue, Int64 cbSize, Int64 cbMaxLength, Int32 iOffset, EPadding ePad)";
    public const string FromSqlBinary = FromBytes + "\r\n   at System.Data.SqlServer.Internal.CXVariantBase.SqlBinaryToSSBytes(SqlBinary sb, Int64 cbMaxLength, Int32 iOffset, EPadding ePad)";

    private const string DateTimeOverflowMessage = "SqlDateTime overflow. Must be between 1/1/1753 12:00:00 AM and 12/31/9999 11:59:59 PM.";
    private const string DateTimeFrames = "   at System.Data.SqlTypes.SqlDateTime.FromTimeSpan(TimeSpan value)\r\n   at System.Data.SqlTypes.SqlDateTime.FromDateTime(DateTime value)\r\n";
    public const string VariantFrames = "   at System.Data.SqlServer.Internal.ObjectBuffer.SetValue(Object newValue)\r\n   at System.Data.SqlServer.Internal.ClrLevelContext.ObjectToSSVariant(CXVariantBase* pxvar, Object value)\r\n";

    // The rest of what the marshalling of a plain CLR value raises (probed
    // 2026-12-28 against SQL Server 2025).

    /// <summary>A null <c>SqlChars</c> or <c>SqlBytes</c> for a type of declared length.</summary>
    public static readonly string NullReference = Describe("System.NullReferenceException", "Object reference not set to an instance of an object.", "\r\n");

    /// <summary>A <c>decimal</c> too large for its declared precision.</summary>
    public static readonly string NumericTruncation = Describe(
        "System.Data.SqlTypes.SqlTruncateException", "Numeric arithmetic causes truncation.",
        "   at System.Data.SqlTypes.SqlDecimal.ConvertToPrecScale(SqlDecimal n, Int32 precision, Int32 scale)\r\n   at System.Data.SqlServer.Internal.CXVariantBase.SqlDecimalToSSNumeric(SqlDecimal sn, Byte bPrec, Byte bScale)\r\n");

    /// <summary>A <c>DateTime</c> before 1753 for a <c>datetime</c>.</summary>
    public static readonly string DateTimeOverflow = Describe("System.Data.SqlTypes.SqlTypeException", DateTimeOverflowMessage, DateTimeFrames);

    /// <summary>A <c>TimeSpan</c> that is no time of day.</summary>
    public static readonly string TimeOverflow = Describe(
        "System.OverflowException", "Arithmetic operation resulted in an overflow.",
        "   at System.Data.SqlServer.Internal.CXVariantBase.TimeSpanToTime(TimeSpan dt, Byte bScale)\r\n");

    /// <summary>A NaN or an infinity, from the constructor of the struct that refuses it, <paramref name="callers"/>' frames beneath.</summary>
    public static string NotFinite(string constructor, string callers) => Describe(
        "System.OverflowException", "Arithmetic Overflow.",
        $"   at System.Data.SqlTypes.{constructor}\r\n{callers}");

    public const string FromNullableDouble = "   at System.Data.SqlServer.Internal.CXVariantBase.NullableOfDoubleToR8(Nullable`1 d)\r\n";

    /// <summary>An empty string for a <c>char?</c>.</summary>
    public static readonly string NoCharacter = Describe(
        "System.ArgumentOutOfRangeException", "Specified argument was out of the range of valid values.",
        "   at System.Data.SqlServer.Internal.CXVariantBase.WSTRToNullableOfChar()\r\n");

    /// <summary>An argument of a scale .NET's <c>decimal</c> can't have.</summary>
    public static readonly string DecimalScale = Describe(
        "System.ArgumentOutOfRangeException", "Decimal's scale value must be between 0 and 28, inclusive.\r\nParameter name: scale",
        "   at System.Decimal..ctor(Int32 lo, Int32 mid, Int32 hi, Boolean isNegative, Byte scale)\r\n   at System.Data.SqlServer.Internal.CXVariantBase.SSNumericToDecimal()\r\n");

    /// <summary>A <c>DateTime</c> before 1753 for a <c>sql_variant</c>.</summary>
    public static readonly string VariantDateTimeOverflow = Describe(
        "System.Data.SqlTypes.SqlTypeException", DateTimeOverflowMessage,
        DateTimeFrames + "   at System.Data.SqlServer.Internal.ObjectBuffer.SetDateTime(DateTime newValue)\r\n" + VariantFrames);

    /// <summary>A NULL of the <c>System.Data.SqlTypes</c> type named, for a <c>sql_variant</c>.</summary>
    public static string VariantOfNull(string typeName) => Describe(
        "System.Data.SqlTypes.SqlNullValueException", "Data is Null. This method or property cannot be called on Null values.",
        $"   at System.Data.SqlTypes.{typeName}.get_Value()\r\n   at System.Data.SqlServer.Internal.ObjectBuffer.Set{typeName}({typeName} newValue)\r\n{VariantFrames}");

    /// <summary>A string or bytes past the 8,000 a <c>sql_variant</c> holds.</summary>
    public static string VariantTruncation(int bytes, bool characters) => Describe(
        "System.Data.SqlServer.TruncationException",
        $"Trying to convert return value or output parameter of size {bytes} bytes to a T-SQL type with a smaller size limit of 8000 bytes.",
        $"   at System.Data.SqlServer.Internal.ObjectBuffer.Set{(characters ? "Chars(Int64 fieldOffset, Char[] buffer" : "Bytes(Int64 fieldOffset, Byte[] buffer")}, Int32 bufferOffset, Int32 length)\r\n{VariantFrames}");

    /// <summary>An object no <c>sql_variant</c> holds.</summary>
    public static string VariantRefused(string message) => Describe(
        "System.ArgumentException", message,
        $"   at Microsoft.SqlServer.Server.SqlMetaData.InferFromValue(Object value, String name)\r\n   at System.Data.SqlServer.Internal.MetaDataUtil.DetermineSPMTypeCode(SqlDbType sdt, Object objValue)\r\n{VariantFrames}");

    /// <summary>
    /// The message as .NET Framework words it: an argument exception names its
    /// parameter on a line of its own rather than in .NET's parenthesized
    /// suffix, a number or date that doesn't parse isn't quoted back, a
    /// Base64 refusal ends in a space, and an unboxing to the wrong value type
    /// is the bare <c>Specified cast is not valid.</c> (probed 2026-10-06
    /// against SQL Server 2025 through <c>int.Parse</c>, <c>long.Parse</c>,
    /// <c>decimal.Parse</c>, <c>double.Parse</c>, <c>Convert.ToInt64</c>,
    /// <c>DateTime.Parse</c>, <c>DateTime.ParseExact</c>,
    /// <c>Convert.FromBase64String</c> and an <c>(int)</c> unboxing).
    /// </summary>
    private static string MessageOf(Exception exception, bool unboxing)
    {
        if (exception is InvalidCastException)
            return unboxing ? "Specified cast is not valid." : exception.Message;
        if (exception is FormatException)
            return FrameworkWording(exception.Message);
        if (exception is not ArgumentException { ParamName: { Length: > 0 } parameter } argument)
            return exception.Message;
        var suffix = $" (Parameter '{parameter}')";
        var head = argument.Message.EndsWith(suffix, StringComparison.Ordinal)
            ? argument.Message[..^suffix.Length]
            : argument.Message;
        return $"{head}\r\nParameter name: {parameter}";
    }

    private static string FrameworkWording(string message)
    {
        if (message.StartsWith("The input string '", StringComparison.Ordinal) && message.EndsWith("' was not in a correct format.", StringComparison.Ordinal))
            return "Input string was not in a correct format.";
        if (message.StartsWith("The input is not a valid Base-64 string", StringComparison.Ordinal))
            return message + " ";
        return QuotedDateTime().Replace(UnquotedIndex().Replace(message, "index $1"), "$1 was not recognized as a valid DateTime.");
    }

    [GeneratedRegex(@"^(The string|String) '.*' was not recognized as a valid DateTime\.", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex QuotedDateTime();

    [GeneratedRegex(@"index '(\d+)'", RegexOptions.CultureInvariant)]
    private static partial Regex UnquotedIndex();

    private static bool IsAuthorVisible(MethodBase method)
    {
        var assembly = method.Module.Assembly;
        return AssemblyLoadContext.GetLoadContext(assembly) is SqlAssemblyLoadContext
            || (ClrHost.IsServerAssembly(assembly) && method.IsPublic && method.DeclaringType is { IsPublic: true });
    }

    private static string Render(MethodBase method)
    {
        var text = new StringBuilder();
        if (method.DeclaringType is { } declaring)
            _ = text.Append(declaring.FullName?.Replace('+', '.')).Append('.');
        _ = text.Append(method.Name).Append('(');
        var parameters = method.GetParameters();
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i > 0)
                _ = text.Append(", ");
            _ = text.Append(parameters[i].ParameterType.Name).Append(' ').Append(parameters[i].Name);
        }

        return text.Append(')').ToString();
    }
}
