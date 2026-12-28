using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Clr;

/// <summary>
/// The manifest facts <c>sys.assemblies</c> / <c>ASSEMBLYPROPERTY</c> project,
/// read straight out of the PE metadata without loading or executing anything.
/// </summary>
internal readonly struct ClrAssemblyIdentity(string name, Version version, string culture, byte[] publicKey, Guid mvid)
{
    public readonly string Name = name;
    public readonly Version Version = version;

    /// <summary>Empty for the neutral culture, which is what SQLCLR assemblies carry.</summary>
    public readonly string Culture = culture;

    /// <summary>Empty when the assembly is not strong-named.</summary>
    public readonly byte[] PublicKey = publicKey;

    public readonly Guid Mvid = mvid;
}

/// <summary>
/// Reads and validates the bytes handed to <c>CREATE ASSEMBLY … FROM 0x…</c>.
/// Everything here works on metadata only — the assembly is never loaded, so a
/// rejected candidate never gets the chance to run a module initializer.
/// </summary>
internal static class ClrAssemblyMetadata
{
    /// <summary>The trailing detail real SQL Server appends to Msg 6544.</summary>
    private const string NativeStubDetail = "Unverifiable PE Header/native stub.";

    /// <summary>
    /// The .NET Framework assemblies real SQL Server's catalog resolves a
    /// reference against, by simple name, with the public key token each has
    /// to carry; anything else is Msg 6503 (probed 2026-10-07 against SQL Server
    /// 2025). The version is not compared — <c>mscorlib, Version=5.0.0.0</c>
    /// resolves — save for <c>Microsoft.SqlServer.Types</c>, which resolves
    /// from 10.0 through 17.x only.
    /// </summary>
    /// <remarks>
    /// So an assembly built for .NET (Core) or .NET Standard — referencing
    /// <c>System.Runtime</c>, <c>System.Private.CoreLib</c>,
    /// <c>netstandard</c>, <c>System.Data.Common</c> or the
    /// <c>Microsoft.SqlServer.Server</c> package — is refused, as on real, and
    /// so are Framework assemblies outside the list (<c>System.Drawing</c>,
    /// <c>System.Runtime.Serialization</c>, <c>Microsoft.CSharp</c> …) and an
    /// unsigned reference to any of them.
    /// </remarks>
    private static readonly FrozenDictionary<string, string> catalogReferences = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CustomMarshalers"] = "b03f5f7f11d50a3a",
        ["Microsoft.SqlServer.Types"] = "89845dcd8080cc91",
        ["Microsoft.VisualBasic"] = "b03f5f7f11d50a3a",
        ["Microsoft.VisualC"] = "b03f5f7f11d50a3a",
        ["mscorlib"] = "b77a5c561934e089",
        ["System"] = "b77a5c561934e089",
        ["System.Configuration"] = "b03f5f7f11d50a3a",
        ["System.Core"] = "b77a5c561934e089",
        ["System.Data"] = "b77a5c561934e089",
        ["System.Data.OracleClient"] = "b77a5c561934e089",
        ["System.Data.SqlXml"] = "b77a5c561934e089",
        ["System.Deployment"] = "b03f5f7f11d50a3a",
        ["System.Numerics"] = "b77a5c561934e089",
        ["System.Security"] = "b03f5f7f11d50a3a",
        ["System.Transactions"] = "b77a5c561934e089",
        ["System.Web.Services"] = "b03f5f7f11d50a3a",
        ["System.Xml"] = "b77a5c561934e089",
        ["System.Xml.Linq"] = "b77a5c561934e089",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Types a <c>SAFE</c> assembly may not reference. Real SQL Server relied
    /// on Code Access Security to block these at run time; .NET removed CAS,
    /// so the simulator refuses them at <c>CREATE ASSEMBLY</c> instead.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The list is type-level rather than namespace-level on purpose: every
    /// compiled assembly carries <c>System.Reflection.Assembly*Attribute</c>
    /// and <c>System.Runtime.InteropServices.ComVisibleAttribute</c> type
    /// references from its own custom attributes, so denying those namespaces
    /// wholesale would reject ordinary, harmless assemblies.
    /// </para>
    /// <para>
    /// <c>System.Environment</c> is absent for the same reason: every C#
    /// iterator method (<c>yield return</c>) compiles to a class whose
    /// <c>GetEnumerator</c> reads <c>Environment.CurrentManagedThreadId</c>,
    /// and an iterator is the ordinary way to write a CLR table-valued
    /// function's init method — one real SQL Server registers as <c>SAFE</c>.
    /// </para>
    /// <para>
    /// <strong>This is defense in depth, not a sandbox.</strong> A metadata
    /// denylist cannot stop a determined assembly — string-driven reflection
    /// and unlisted APIs remain reachable — and .NET offers no in-process
    /// isolation to fall back on. The real control over untrusted assembly
    /// bytes is the host-level <c>Simulation.EnableClr</c> opt-in.
    /// </para>
    /// </remarks>
    private static readonly FrozenSet<string> deniedTypes = FrozenSet.ToFrozenSet(
        [
            "System.Activator",
            "System.AppDomain",
            "System.IO.Directory",
            "System.IO.DirectoryInfo",
            "System.IO.DriveInfo",
            "System.IO.File",
            "System.IO.FileInfo",
            "System.IO.FileStream",
            "System.IO.FileSystemWatcher",
            "System.IO.StreamReader",
            "System.IO.StreamWriter",
            "System.Reflection.Assembly",
            "System.Reflection.ConstructorInfo",
            "System.Reflection.FieldInfo",
            "System.Reflection.MethodInfo",
            "System.Reflection.Module",
            "System.Reflection.PropertyInfo",
            "System.Runtime.InteropServices.GCHandle",
            "System.Runtime.InteropServices.Marshal",
            "System.Runtime.InteropServices.NativeLibrary",
        ],
        StringComparer.Ordinal);

    /// <summary>
    /// Namespace prefixes a <c>SAFE</c> assembly may not reference at all.
    /// Unlike <see cref="deniedTypes"/> these carry no attribute traffic, so a
    /// prefix match is safe.
    /// </summary>
    private static readonly string[] deniedNamespacePrefixes =
    [
        "Microsoft.Win32",
        "System.Diagnostics.Process",
        "System.Net",
        "System.Reflection.Emit",
        "System.Runtime.Loader",
        "System.Security.Permissions",
    ];

    /// <summary>
    /// Reads the manifest identity. Throws
    /// <see cref="SimulatedSqlException"/> (Msg 6544) when the bytes are not a
    /// managed assembly at all.
    /// </summary>
    public static ClrAssemblyIdentity ReadIdentity(byte[] content, string verb, string assemblyName)
    {
        using var peReader = OpenPortableExecutable(content, verb, assemblyName);
        return ReadIdentity(peReader.GetMetadataReader());
    }

    private static ClrAssemblyIdentity ReadIdentity(MetadataReader metadata)
    {
        var definition = metadata.GetAssemblyDefinition();
        return new(
            metadata.GetString(definition.Name),
            definition.Version,
            metadata.GetString(definition.Culture),
            definition.PublicKey.IsNil ? [] : metadata.GetBlobBytes(definition.PublicKey),
            metadata.GetGuid(metadata.GetModuleDefinition().Mvid));
    }

    /// <summary>
    /// The <c>sys.assemblies.clr_name</c> / <c>ASSEMBLYPROPERTY(…, 'CLRName')</c>
    /// projection: the binding identity, lowercased.
    /// </summary>
    /// <remarks>
    /// The version reads <c>0.0.0.0</c> for an assembly without a strong name
    /// — probe-confirmed against SQL Server 2025, which reports
    /// <c>version=0.0.0.0</c> in <c>clr_name</c> for <c>regex_clr.dll</c> while
    /// <c>ASSEMBLYPROPERTY(…, 'VersionMajor')</c> and friends report the real
    /// <c>1.0.5100.29893</c> off the same manifest. Version participates in
    /// binding only for strong-named assemblies, so a simple name binds
    /// version-agnostically. The strong-named case is unprobed.
    /// </remarks>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Globalization",
        "CA1308:Normalize strings to uppercase",
        Justification = "sys.assemblies.clr_name is a lowercase projection in real SQL Server; this reproduces that format rather than normalizing for comparison.")]
    public static string BuildClrName(byte[] content)
    {
        using var peReader = OpenPortableExecutable(content, "CREATE", "");
        var identity = ReadIdentity(peReader.GetMetadataReader());
        var signed = identity.PublicKey.Length > 0;
        var version = signed ? identity.Version : new Version(0, 0, 0, 0);
        var token = signed ? Convert.ToHexStringLower(ComputePublicKeyToken(identity.PublicKey)) : "null";
        var culture = identity.Culture.Length == 0 ? "neutral" : identity.Culture.ToLowerInvariant();

        return $"{identity.Name.ToLowerInvariant()}, version={version}, culture={culture}, publickeytoken={token}, processorarchitecture=msil";
    }

    /// <summary>
    /// The low 8 bytes of the SHA-1 of the public key, reversed — the standard
    /// strong-name token derivation.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "The strong-name public key token is defined by ECMA-335 as the truncated SHA-1 of the public key; the algorithm is dictated by the format being read, not chosen for security.")]
    private static byte[] ComputePublicKeyToken(byte[] publicKey)
    {
        var hash = System.Security.Cryptography.SHA1.HashData(publicKey);
        var token = new byte[8];
        for (var i = 0; i < 8; i++)
            token[i] = hash[hash.Length - 1 - i];
        return token;
    }

    /// <summary>
    /// The first of the static <c>CREATE ASSEMBLY</c> checks on the bytes,
    /// which real makes ahead of its permission-set refusal: the candidate must
    /// be a pure-IL managed assembly (Msg 6544), whose identity is returned.
    /// </summary>
    public static ClrAssemblyIdentity VerifyImage(byte[] content, string assemblyName, string verb)
    {
        using var peReader = OpenPortableExecutable(content, verb, assemblyName);
        if ((peReader.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0)
            throw SimulatedSqlException.AssemblyMalformed(verb, assemblyName, NativeStubDetail);
        return ReadIdentity(peReader.GetMetadataReader());
    }

    /// <summary>
    /// The check real makes after the permission-set refusal and ahead of its
    /// duplicate-MVID and <c>clr strict security</c> checks: every reference
    /// the assembly makes resolves in the catalog (Msg 6503) — to one of the
    /// Framework assemblies real hosts, or by its identity, whatever name it is
    /// registered under, to one of the database's own, which are returned
    /// (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    public static SqlAssembly[] ResolveReferences(byte[] content, string assemblyName, string verb, Database database)
    {
        var resolved = new List<SqlAssembly>();
        using var peReader = OpenPortableExecutable(content, verb, assemblyName);
        var metadata = peReader.GetMetadataReader();
        foreach (var handle in metadata.AssemblyReferences)
        {
            if (InCatalog(metadata, handle))
                continue;
            var identity = DescribeReference(metadata, handle);
            SqlAssembly? registered = null;
            foreach (var (_, candidate) in database.Assemblies)
            {
                if (candidate.ClrName.StartsWith(identity + ",", StringComparison.Ordinal))
                    registered = candidate;
            }
            resolved.Add(registered ?? throw SimulatedSqlException.ReferencedAssemblyNotInCatalog(identity + "."));
        }
        return [.. resolved];
    }

    private static bool InCatalog(MetadataReader metadata, AssemblyReferenceHandle handle)
    {
        var reference = metadata.GetAssemblyReference(handle);
        if (!catalogReferences.TryGetValue(metadata.GetString(reference.Name), out var token)
            || ReferenceToken(metadata, reference) is not { } written
            || !written.Equals(token, StringComparison.Ordinal))
        {
            return false;
        }
        return !metadata.StringComparer.Equals(reference.Name, "Microsoft.SqlServer.Types", ignoreCase: true)
            || reference.Version.Major is >= 10 and <= 17;
    }

    /// <summary>The public key token a reference carries, in lowercase hex, or null for an unsigned one.</summary>
    private static string? ReferenceToken(MetadataReader metadata, AssemblyReference reference)
    {
        if (reference.PublicKeyOrToken.IsNil)
            return null;
        var bytes = metadata.GetBlobBytes(reference.PublicKeyOrToken);
        return Convert.ToHexStringLower((reference.Flags & AssemblyFlags.PublicKey) != 0 ? ComputePublicKeyToken(bytes) : bytes);
    }

    /// <summary>
    /// The second half of the static <c>CREATE ASSEMBLY</c> validation: a
    /// <c>SAFE</c> assembly may not declare P/Invoke, mutable statics, or
    /// references into the denied API surface.
    /// </summary>
    public static void VerifySafeContent(byte[] content, string assemblyName, AssemblyPermissionSet permissionSet, string verb)
    {
        // EXTERNAL_ACCESS / UNSAFE opt out of the API restrictions, matching
        // real SQL Server's permission-set ladder.
        if (permissionSet != AssemblyPermissionSet.Safe)
            return;

        using var peReader = OpenPortableExecutable(content, verb, assemblyName);
        var metadata = peReader.GetMetadataReader();

        if (metadata.GetTableRowCount(TableIndex.ImplMap) > 0)
            throw SimulatedSqlException.AssemblyFailedVerification(verb, assemblyName, ": P/Invoke declarations are not allowed in SAFE assemblies.");

        foreach (var handle in metadata.TypeReferences)
        {
            var typeReference = metadata.GetTypeReference(handle);
            var ns = metadata.GetString(typeReference.Namespace);
            var fullName = ns.Length == 0
                ? metadata.GetString(typeReference.Name)
                : $"{ns}.{metadata.GetString(typeReference.Name)}";

            if ((deniedTypes.Contains(fullName) && !AsksOnlyItsIdentity(metadata, handle, fullName)) || IsDeniedNamespace(ns))
                throw SimulatedSqlException.AssemblyFailedVerification(verb, assemblyName, $": type '{fullName}' is not allowed in SAFE assemblies.");
        }

        foreach (var typeHandle in metadata.TypeDefinitions)
        {
            var typeDefinition = metadata.GetTypeDefinition(typeHandle);
            foreach (var fieldHandle in typeDefinition.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);
                const FieldAttributes mutableStatic = FieldAttributes.Static;
                if ((field.Attributes & mutableStatic) == 0)
                    continue;
                if ((field.Attributes & (FieldAttributes.InitOnly | FieldAttributes.Literal)) != 0)
                    continue;
                // The C# compiler's lambda cache — `<>c.<>9__0_0`, mutable
                // and static — is exempt: real registers a SAFE assembly
                // holding one (probed 2026-09-28 against SQL Server 2025).
                // No source-declared name can start with `<`.
                if (metadata.StringComparer.StartsWith(field.Name, "<") || metadata.StringComparer.StartsWith(typeDefinition.Name, "<"))
                    continue;

                throw SimulatedSqlException.AssemblyMutableStaticField(
                    verb,
                    metadata.GetString(typeDefinition.Name),
                    "SAFE",
                    assemblyName,
                    metadata.GetString(field.Name));
            }
        }
    }

    /// <summary>
    /// Whether an assembly uses <c>System.Reflection.Assembly</c> for no more
    /// than its own name and version, as tSQLt's does, which real registers
    /// as <c>SAFE</c> (probed 2026-12-27 against SQL Server 2025). Any other
    /// member of the type, the loading ones above all, keeps it denied, and so
    /// does a type built on it or a signature naming it as a type of its own,
    /// either of which could reach those members under another parent.
    /// </summary>
    private static bool AsksOnlyItsIdentity(MetadataReader metadata, TypeReferenceHandle type, string fullName)
    {
        if (fullName != "System.Reflection.Assembly")
            return false;
        foreach (var handle in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind == HandleKind.TypeReference && (TypeReferenceHandle)member.Parent == type
                && metadata.GetString(member.Name) is not ("GetExecutingAssembly" or "GetName" or "get_FullName"))
            {
                return false;
            }
        }
        foreach (var handle in metadata.TypeDefinitions)
        {
            if (metadata.GetTypeDefinition(handle).BaseType is { IsNil: false } baseType && baseType == (EntityHandle)type)
                return false;
        }
        for (var row = 1; row <= metadata.GetTableRowCount(TableIndex.TypeSpec); row++)
        {
            var specification = metadata.GetTypeSpecification(MetadataTokens.TypeSpecificationHandle(row));
            if (specification.DecodeSignature(new MentionOf(type), genericContext: null))
                return false;
        }
        return true;
    }

    /// <summary>Decodes a signature to whether it names one type, however it encodes the reference.</summary>
    private sealed class MentionOf(TypeReferenceHandle type) : ISignatureTypeProvider<bool, object?>
    {
        public bool GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => handle == type;

        public bool GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public bool GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => false;

        public bool GetPrimitiveType(PrimitiveTypeCode typeCode) => false;

        public bool GetGenericMethodParameter(object? genericContext, int index) => false;

        public bool GetGenericTypeParameter(object? genericContext, int index) => false;

        public bool GetArrayType(bool elementType, ArrayShape shape) => elementType;

        public bool GetByReferenceType(bool elementType) => elementType;

        public bool GetPinnedType(bool elementType) => elementType;

        public bool GetPointerType(bool elementType) => elementType;

        public bool GetSZArrayType(bool elementType) => elementType;

        public bool GetModifiedType(bool modifier, bool unmodifiedType, bool isRequired) => modifier || unmodifiedType;

        public bool GetFunctionPointerType(MethodSignature<bool> signature) => signature.ReturnType || signature.ParameterTypes.Contains(true);

        public bool GetGenericInstantiation(bool genericType, System.Collections.Immutable.ImmutableArray<bool> typeArguments) => genericType || typeArguments.Contains(true);
    }

    private static bool IsDeniedNamespace(string ns) => Array.Exists(
        deniedNamespacePrefixes,
        prefix => ns.Equals(prefix, StringComparison.Ordinal) || ns.StartsWith(prefix + ".", StringComparison.Ordinal));

    /// <summary>
    /// The lowercase full identity real SQL Server names in Msg 6503, including
    /// its trailing period inside the quotes.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Globalization",
        "CA1308:Normalize strings to uppercase",
        Justification = "Msg 6503 names the reference in lowercase in real SQL Server; this reproduces that text rather than normalizing for comparison.")]
    private static string DescribeReference(MetadataReader metadata, AssemblyReferenceHandle handle)
    {
        var reference = metadata.GetAssemblyReference(handle);
        // An unsigned reference's version reads 0.0.0.0, as clr_name's does
        // (probed 2026-10-07 against SQL Server 2025).
        var token = ReferenceToken(metadata, reference);
        var culture = reference.Culture.IsNil || metadata.GetString(reference.Culture).Length == 0
            ? "neutral"
            : metadata.GetString(reference.Culture).ToLowerInvariant();

        return $"{metadata.GetString(reference.Name).ToLowerInvariant()}, version={(token is null ? new Version(0, 0, 0, 0) : reference.Version)}, culture={culture}, publickeytoken={token ?? "null"}";
    }

    /// <summary>
    /// Opens the image for metadata-only inspection. Ownership of the reader
    /// transfers to the caller — every <see cref="MetadataReader"/> it hands
    /// out points into memory the <see cref="PEReader"/> owns, so the reader
    /// must outlive the metadata borrow.
    /// </summary>
    private static PEReader OpenPortableExecutable(byte[] content, string verb, string assemblyName)
    {
        PEReader? peReader = null;
        try
        {
            peReader = new PEReader(new MemoryStream(content, writable: false));
            return peReader.HasMetadata && peReader.GetMetadataReader().IsAssembly
                ? peReader
                : throw SimulatedSqlException.AssemblyMalformed(verb, assemblyName, NativeStubDetail);
        }
        catch (Exception ex) when (ex is BadImageFormatException or ArgumentException or IOException)
        {
            peReader?.Dispose();
            throw SimulatedSqlException.AssemblyMalformed(verb, assemblyName, NativeStubDetail);
        }
        catch
        {
            peReader?.Dispose();
            throw;
        }
    }
}
