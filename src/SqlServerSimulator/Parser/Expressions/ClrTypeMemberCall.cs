using System.Data.SqlTypes;
using System.Reflection;
using SqlServerSimulator.Clr;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// A member of a CLR user-defined type read in a query: a property or field
/// (<c>@p.X</c>, <c>t.col.X</c>), an instance method (<c>@p.Distance()</c>) or
/// a static one through the type (<c>Point::Make(1, 2)</c>,
/// <c>Point::[Null]</c>).
/// </summary>
/// <remarks>
/// <para>
/// The member binds while the statement compiles, since the receiver's type is
/// known there (probed 2026-09-28 against SQL Server 2025): a missing property
/// or field is Msg 6592, a missing method Msg 6506 state 10, a method called
/// with the wrong argument count Msg 174, an instance property named through
/// the type Msg 6584, and a mutator method read for its value Msg 6200.
/// </para>
/// <para>
/// A NULL receiver reads NULL without calling in, unless the method or the
/// property's getter is marked <c>InvokeIfReceiverIsNull</c>, and so does a
/// NULL argument to one marked <c>OnNullCall = false</c>. Arguments convert to
/// the method's parameter types as a function's do, a NULL of a CLR type passing
/// that type's <c>Null</c>; a string result is <c>nvarchar(4000)</c>, longer
/// being Msg 6522 like any other throw.
/// </para>
/// </remarks>
internal sealed class ClrTypeMemberCall : Expression
{
    private readonly ClrUserDefinedType udt;
    private readonly Expression? receiver;
    private readonly MemberInfo member;
    private readonly Expression[] arguments;
    private readonly SqlType[] parameterTypes;
    private readonly SqlType resultType;
    private readonly bool skipsNullArguments;
    private readonly bool takesNullReceiver;

    private ClrTypeMemberCall(ClrUserDefinedType udt, Expression? receiver, MemberInfo member, Expression[] arguments, SqlType[] parameterTypes, SqlType resultType)
    {
        this.udt = udt;
        this.receiver = receiver;
        this.member = member;
        this.arguments = arguments;
        this.parameterTypes = parameterTypes;
        this.resultType = resultType;
        if (member is PropertyInfo { GetMethod: { } getter })
        {
            this.takesNullReceiver = ClrAttributes.MethodFlag(getter, "InvokeIfReceiverIsNull") == true;
        }
        else if (member is MethodInfo method)
        {
            this.takesNullReceiver = ClrAttributes.MethodFlag(method, "InvokeIfReceiverIsNull") == true;
            this.skipsNullArguments = SkipsNullArguments(method);
        }
    }

    /// <summary>
    /// The CLR type <paramref name="receiver"/> evaluates to, when it names a
    /// value a member can be read from: a variable, a column the query scope
    /// binds, or any other expression of the type. <see langword="null"/>
    /// otherwise — including every name that doesn't bind as a column, which
    /// is what leaves <c>alias.column</c> an ordinary reference.
    /// </summary>
    public static ClrUdtSqlType? ReceiverType(Expression receiver, ParserContext context)
    {
        try
        {
            switch (receiver)
            {
                case VariableReference variable:
                    return variable.DeclaredType as ClrUdtSqlType;
                case Reference reference:
                    if (reference.ReferencedName.Count > 2)
                        return null;
                    if (context.DeclaredColumnTypes is { } declaredColumnType)
                        return declaredColumnType(reference.ReferencedName) as ClrUdtSqlType;
                    if (context.ScopeSources is { Length: > 0 } sources)
                    {
                        var (source, column) = Selection.FindSourceColumn(sources, reference.ReferencedName);
                        if (source >= 0)
                            return sources[source].Columns[column].Type as ClrUdtSqlType;
                    }

                    return context.OuterTypeResolver is { } resolveType ? resolveType(reference.ReferencedName) as ClrUdtSqlType : null;
                default:
                    return receiver.GetSqlType(context.Batch, context.OuterTypeResolver ?? (name => throw SimulatedSqlException.InvalidColumnName(name))) as ClrUdtSqlType;
            }
        }
        catch (SimulatedSqlException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a member of <paramref name="receiver"/>. Cursor enters on the
    /// member's name; on return it sits on the closing <c>)</c> of a method
    /// call, or still on the name of a property.
    /// </summary>
    public static ClrTypeMemberCall ParseInstance(Expression receiver, ClrUdtSqlType type, string memberName, ParserContext context) =>
        Parse(type.Udt, receiver, memberName, context);

    /// <summary>
    /// Parses <c>type::member</c>. Cursor enters on the member's name; on
    /// return it sits on the closing <c>)</c> of a method call, or still on the
    /// name of a property.
    /// </summary>
    public static ClrTypeMemberCall ParseStatic(ClrUdtSqlType type, ParserContext context) =>
        context.Token is Name name
            ? Parse(type.Udt, null, name.Value, context)
            : throw SimulatedSqlException.SyntaxErrorNear(context);

    private static ClrTypeMemberCall Parse(ClrUserDefinedType udt, Expression? receiver, string memberName, ParserContext context)
    {
        Simulation.RequireClrWhileCompiling(context.Batch);
        var isStatic = receiver is null;
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is not Operator { Character: '(' })
        {
            context.RestoreCheckpoint(checkpoint);
            var dataMember = udt.FindDataMember(memberName, isStatic)
                ?? throw (isStatic && udt.FindDataMember(memberName, isStatic: false) is not null
                    ? SimulatedSqlException.ClrPropertyNotStatic(memberName, udt.ClassName, udt.Assembly.Name)
                    : SimulatedSqlException.ClrPropertyNotFound(memberName, udt.ClassName, udt.Assembly.Name));

            var memberType = dataMember is PropertyInfo property ? property.PropertyType : ((FieldInfo)dataMember).FieldType;
            return new ClrTypeMemberCall(udt, receiver, dataMember, [], [], ResultTypeOf(udt, memberType, memberName, context));
        }

        var arguments = new List<Expression>();
        context.MoveNextRequired();
        if (context.Token is not Operator { Character: ')' })
        {
            arguments.Add(Parse(context));
            while (context.Token is Operator { Character: ',' })
            {
                context.MoveNextRequired();
                arguments.Add(Parse(context));
            }

            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }

        var candidates = udt.FindMethods(memberName, isStatic);
        if (candidates.Length == 0)
            throw SimulatedSqlException.ClrMethodNotFound(memberName, udt.ClassName, udt.Assembly.Name, state: 10);
        var method = Array.Find(candidates, candidate => candidate.GetParameters().Length == arguments.Count)
            ?? throw SimulatedSqlException.FunctionRequiresNArguments(memberName, candidates[0].GetParameters().Length);
        if (IsMutator(method))
            throw SimulatedSqlException.ClrMutatorInReadOnlyContext(memberName, udt.ClassName, udt.Assembly.Name);

        var parameters = method.GetParameters();
        var parameterTypes = new SqlType[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
            parameterTypes[i] = ParameterTypeOf(udt, parameters[i].ParameterType, memberName, i + 1, context);
        return new ClrTypeMemberCall(udt, receiver, method, [.. arguments], parameterTypes, ResultTypeOf(udt, method.ReturnType, memberName, context));
    }

    /// <summary>Whether <paramref name="method"/> is marked <c>SqlMethod(IsMutator = true)</c>.</summary>
    internal static bool IsMutator(MethodInfo method) => ClrAttributes.MethodFlag(method, "IsMutator") == true;

    /// <summary>Whether <paramref name="method"/> is marked <c>SqlMethod(OnNullCall = false)</c>: a NULL argument answers for it, NULL.</summary>
    internal static bool SkipsNullArguments(MethodInfo method) => ClrAttributes.MethodFlag(method, "OnNullCall") == false;

    /// <summary>
    /// The T-SQL type a CLR member's type reads as: the
    /// <see cref="System.Data.SqlTypes"/> structs and plain primitives as a
    /// SQLCLR routine binds them, a string as <c>nvarchar(4000)</c>, a binary
    /// as <c>varbinary(8000)</c>, a <c>SqlChars</c> or <c>SqlBytes</c> as the
    /// MAX form of either, an exact numeric as <c>decimal(38,0)</c>, and a
    /// registered CLR type as itself; any other is Msg 6563 (every type probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SqlType ResultTypeOf(ClrUserDefinedType udt, Type clrType, string memberName, ParserContext context) =>
        SqlTypeOf(clrType, context) ?? throw SimulatedSqlException.ClrMemberTypeNotValid(memberName, udt.ClassName, udt.Assembly.ClrSimpleName);

    /// <summary><see cref="ResultTypeOf"/> for the parameter of a method at <paramref name="position"/>, from 1; a type it can't have is Msg 6564.</summary>
    internal static SqlType ParameterTypeOf(ClrUserDefinedType udt, Type clrType, string memberName, int position, ParserContext context) =>
        SqlTypeOf(clrType, context) ?? throw SimulatedSqlException.ClrMethodParameterNotValid(memberName, udt.ClassName, udt.Assembly.ClrSimpleName, position);

    private static SqlType? SqlTypeOf(Type clrType, ParserContext context)
    {
        var type = Nullable.GetUnderlyingType(clrType) ?? clrType;
        var collation = context.Batch.CurrentDatabase.Collation;
        return type == typeof(SqlString) || type == typeof(string) || type == typeof(char[]) ? NVarcharSqlType.Get(4000, collation, Coercibility.CoercibleDefault)
            : type == typeof(SqlChars) ? NVarcharSqlType.Get(SqlType.MaxLengthSentinel, collation, Coercibility.CoercibleDefault)
            : type == typeof(SqlInt32) || type == typeof(int) ? SqlType.Int32
            : type == typeof(SqlInt64) || type == typeof(long) ? SqlType.BigInt
            : type == typeof(SqlInt16) || type == typeof(short) ? SqlType.SmallInt
            : type == typeof(SqlByte) || type == typeof(byte) ? SqlType.TinyInt
            : type == typeof(SqlBoolean) || type == typeof(bool) ? SqlType.Bit
            : type == typeof(SqlDouble) || type == typeof(double) ? SqlType.Float
            : type == typeof(SqlSingle) || type == typeof(float) ? SqlType.Real
            : type == typeof(SqlDecimal) || type == typeof(decimal) ? SqlType.GetDecimal(38, 0)
            : type == typeof(SqlMoney) ? SqlType.Money
            : type == typeof(SqlDateTime) || type == typeof(DateTime) ? SqlType.DateTime
            : type == typeof(SqlGuid) || type == typeof(Guid) ? SqlType.UniqueIdentifier
            : type == typeof(SqlBinary) || type == typeof(byte[]) ? VarbinarySqlType.Get(8000)
            : type == typeof(SqlBytes) ? VarbinarySqlType.Get(SqlType.MaxLengthSentinel)
            : type == typeof(SqlXml) ? SqlType.Xml
            : type == typeof(char) ? NCharSqlType.Get(1, collation, Coercibility.CoercibleDefault)
            : type == typeof(TimeSpan) ? SqlType.GetTime(7)
            : type == typeof(DateTimeOffset) ? SqlType.GetDateTimeOffset(7)
            : type == typeof(object) ? SqlType.SqlVariant
            : ClrUserDefinedType.FindByClrType(context.Batch.CurrentDatabase, type)?.SqlType;
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (this.member is MethodInfo method)
        {
            var parameters = method.GetParameters();
            for (var i = 0; i < parameters.Length; i++)
                RequireArgument(this.arguments[i], this.arguments[i].GetSqlType(batch, resolveColumnType), this.parameterTypes[i], parameters[i].ParameterType);
        }
        return this.resultType;
    }

    /// <summary>
    /// Refuses an argument no assignment would convert, and one of any other
    /// kind than its own to a .NET struct with no primitive form, which only a
    /// <see cref="System.Data.SqlTypes"/> parameter converts to (Msg 206,
    /// probed 2026-12-28 against SQL Server 2025 over every pair).
    /// </summary>
    internal static void RequireArgument(Expression argument, SqlType given, SqlType parameter, Type clrType)
    {
        AssignmentRules.RequireAssignable(argument, given, parameter);
        if (IsUntypedNullLiteral(argument))
            return;
        var type = Nullable.GetUnderlyingType(clrType) ?? clrType;
        var taken = type == typeof(decimal) ? given is DecimalSqlType or MoneySqlType or SmallMoneySqlType
            : type == typeof(DateTime) ? given is DateSqlType or DateTimeSqlType or SmallDateTimeSqlType or DateTime2SqlType
            : type == typeof(TimeSpan) ? given is TimeSqlType
            : type == typeof(DateTimeOffset) ? given is DateTimeOffsetSqlType
            : type != typeof(Guid) || given is UniqueIdentifierSqlType;
        if (!taken)
            throw SimulatedSqlException.OperandTypeClash(given is DecimalSqlType && argument.ResultReportsNumeric ? "numeric" : SimulatedSqlException.FamilyRootName(given), type.FullName!);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        if (runtime.Batch.IsSkipping)
            return SqlValue.Null(this.resultType);

        object? target = null;
        if (this.receiver is not null)
        {
            var value = this.receiver.Run(runtime);
            if (value.IsNull && !this.takesNullReceiver)
                return SqlValue.Null(this.resultType);
            target = value.IsNull ? this.udt.ToClr(value) : this.udt.Deserialize(value.AsClrUdtBytes);
        }

        object? result;
        switch (this.member)
        {
            case PropertyInfo property:
                result = this.udt.Invoke(property.GetMethod!, target, null);
                break;
            case FieldInfo field:
                result = field.GetValue(target);
                break;
            default:
                var method = (MethodInfo)this.member;
                var parameters = method.GetParameters();
                var values = new object?[parameters.Length];
                for (var i = 0; i < values.Length; i++)
                {
                    var argument = this.arguments[i].Run(runtime);
                    if (argument.IsNull && this.skipsNullArguments)
                        return SqlValue.Null(this.resultType);
                    values[i] = ArgumentToClr(argument, this.parameterTypes[i], parameters[i].ParameterType, $"{this.udt.ClassName}::{method.Name}", i + 1);
                }
                result = ClrFunctionCall.Invoke(runtime.Batch, this.udt.Name, this.udt.Assembly, ClrAttributes.DataAccess(method), method, target, values, throwState: 2);
                break;
        }

        return this.ResultFromClr(result);
    }

    /// <summary>
    /// An argument or assigned value converted to the parameter's
    /// <paramref name="declared"/> type and marshalled as its
    /// <paramref name="clrType"/>; an exact numeric keeps its own precision and
    /// scale, any other number becoming whole (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    internal static object? ArgumentToClr(SqlValue given, SqlType declared, Type clrType, string memberName, int position) =>
        ClrTypeMarshaller.Argument(
            declared is DecimalSqlType
                ? given.Type switch
                {
                    DecimalSqlType => given,
                    MoneySqlType => given.CoerceTo(SqlType.GetDecimal(19, 4)),
                    SmallMoneySqlType => given.CoerceTo(SqlType.GetDecimal(10, 4)),
                    _ => given.CoerceTo(declared),
                }
                : given.CoerceTo(declared),
            clrType,
            memberName,
            position,
            throwState: 1);

    /// <summary>
    /// The member's result as a value of its type, as a routine's is; one the
    /// type can't hold is Msg 6522 at state 1, where a throw from the member
    /// itself is state 2 (probed 2026-09-28 and 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    private SqlValue ResultFromClr(object? result)
    {
        var clrType = this.member switch
        {
            PropertyInfo property => property.PropertyType,
            FieldInfo field => field.FieldType,
            _ => ((MethodInfo)this.member).ReturnType,
        };
        return ClrTypeMarshaller.TryFromClr(result, clrType, this.resultType, out var value, out var refusal)
            ? value
            : throw SimulatedSqlException.ClrRoutineThrew(this.udt.Name, refusal, state: 1);
    }

    internal override string DebugDisplay() => this.receiver is null
        ? $"{this.udt.Name}::{this.member.Name}({string.Join(", ", this.arguments.Select(a => a.DebugDisplay()))})"
        : $"{this.receiver.DebugDisplay()}.{this.member.Name}({string.Join(", ", this.arguments.Select(a => a.DebugDisplay()))})";

    internal override void Describe(NodeShape shape) =>
        shape.Local(this.udt).Local(this.member.Name).Local(this.member.MetadataToken).Child(this.receiver).Children(this.arguments);
}
