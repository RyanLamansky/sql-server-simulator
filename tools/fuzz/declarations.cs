#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// declarations.cs <first seed> <count> <show>: random table declarations and alterations, real beside the simulator, errors and catalog compared
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Globalization; using System.Text;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
foreach (var c in new[] { sim, real }) { using var k = c.CreateCommand(); k.CommandText = "if object_id('par') is null create table par (id int not null constraint par_pk primary key, u int not null constraint par_uq unique, a int not null, b int not null, constraint par_ab unique (a, b))"; k.ExecuteNonQuery(); }
var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
string[] types = ["int", "int", "int", "bigint", "smallint", "varchar(20)", "nvarchar(30)", "char(5)", "decimal(9, 2)", "datetime2(3)", "date", "bit", "float", "uniqueidentifier", "varbinary(16)", "varchar(max)", "xml", "money", "rowversion", "sql_variant", "time(2)", "nchar(4)", "real", "sysname"];
var differ = 0; var groups = new Dictionary<string, (int N, string First)>(); var ok = 0; var statements = 0; var refusals = 0;
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); var t = "t" + seed; var cols = new List<string>(); var plain = new List<string>(); var declared = new List<(string Name, string Type, bool Ident)>(); var ints = new List<string>(); var uniq = 0; var wild = seed % 5 == 0; var keyed = false; var clustered = false; var identity = false;
    bool P(int n) => r.Next(n) == 0; string Pick(params string[] a) => a[r.Next(a.Length)];
    string Col() => cols.Count == 0 ? "nosuch" : wild && P(30) ? "nosuch" : Q(cols[r.Next(cols.Count)]);
    string Q(string c) => r.Next(6) switch { 0 => "[" + c + "]", 1 => c.ToUpperInvariant(), _ => c };
    string Nm(string p) => P(3) ? "" : $"constraint {p}{seed}_{(wild && P(20) ? 0 : uniq++)} ";
    string Dir() => r.Next(5) switch { 0 => " desc", 1 => " asc", _ => "" };
    string List(int max, bool dir) { var l = Enumerable.Range(0, 1 + r.Next(max)).Select(_ => Col()); if (!wild) l = l.DistinctBy(z => z.Trim('[', ']').ToLowerInvariant()); return string.Join(", ", l.Select(z => z + (dir ? Dir() : ""))); }
    string Clus() { switch (r.Next(6)) { case 0 when wild || !clustered: clustered = true; return " clustered"; case 1: return " nonclustered"; default: return ""; } }
    bool Key(int n) { if (!P(n) || (keyed && !wild)) return false; keyed = true; return true; }
    string With() => r.Next(8) switch { 0 => " with (fillfactor = 80)", 1 => " with (ignore_dup_key = on)", 2 => " with (pad_index = on, fillfactor = 70)", 3 => " with (data_compression = page)", _ => "" };
    string Cond() => r.Next(8) switch { 0 => $"{Col()} > 0", 1 => $"{Col()} is not null", 2 => $"{Col()} in (1, 2, 3)", 3 => $"{Col()} <> 5 and {Col()} >= 1", 4 => $"len({Col()}) > 1", 5 => $"{Col()} between 1 and 9", 6 => $"[{t}].{Col()} = 3", _ => $"{Col()} = 'x'" };
    string Filter() => ints.Count > 0 && P(2) ? r.Next(3) switch { 0 => $"{Q(ints[r.Next(ints.Count)])} > 0", 1 => $"{Q(ints[r.Next(ints.Count)])} in (1, 2, 3)", _ => $"{Q(ints[r.Next(ints.Count)])} <> 5 and {Q(ints[r.Next(ints.Count)])} >= 1" } : plain.Count > 0 ? $"{Q(plain[r.Next(plain.Count)])} is not null" : "1 = 1";
    string Def() => r.Next(8) switch { 0 => "default 1", 1 => "default (getdate())", 2 => "default 'x'", 3 => "default null", 4 => "default (1 + 2)", 5 => "default 7", 6 => "default -1.5", _ => "default (N'y')" };
    string Expr() => r.Next(9) switch { 0 => $"{Col()} + 1", 1 => $"{Col()} * {Col()}", 2 => $"concat({Col()}, '-', {Col()})", 3 => $"isnull({Col()}, 0)", 4 => $"upper({Col()})", 5 => $"case when {Col()} > 1 then 1 else 0 end", 6 => $"convert(varchar(10), {Col()})", 7 => $"abs({Col()})", _ => $"datepart(year, {Col()})" };
    string Column(bool adding)
    {
        var name = wild && P(20) && cols.Count > 0 ? cols[0] : "c" + cols.Count + Pick("", "x", " y").Trim(); var sb = new StringBuilder();
        if (P(6) && cols.Count > 0) { sb.Append($"{name} as ({Expr()})"); if (P(3)) sb.Append(" persisted"); if (P(20)) sb.Append(" not null"); if (P(5)) sb.Append($" {Nm("uq")}unique{Clus()}"); cols.Add(name); return sb.ToString(); }
        var type = types[r.Next(types.Length)]; sb.Append($"{name} {type}");
        if (type.Contains("char") && P(8)) sb.Append(" collate Latin1_General_CS_AS");
        var sparse = P(wild ? 12 : 30); if (sparse) sb.Append(" sparse"); var ident = P(8) && (wild || (!identity && type is "int" or "bigint" or "smallint")); identity |= ident; if (ident) sb.Append(" identity" + Pick("", "(5, 2)"));
        if (P(5) && (wild || !ident && type != "rowversion")) sb.Append($" {Nm("df")}{Def()}");
        sb.Append(r.Next(5) switch { 0 or 1 when wild || !sparse => " not null", 2 when wild || !ident => " null", _ => "" });
        cols.Add(name); plain.Add(name); declared.Add((name, type, ident)); if (type is "int" or "bigint" or "smallint") ints.Add(name);
        if (Key(8)) sb.Append($" {Nm("pk")}primary key{Clus()}"); else if (P(8)) sb.Append($" {Nm("uq")}unique{Clus()}{With()}");
        if (P(10)) sb.Append($" {Nm("ck")}check ({Cond()})");
        if (P(14) && (wild || type is "int")) sb.Append($" {Nm("fk")}references par{(wild ? Pick("", " (id)", " (u)", " (a)") : Pick("", " (id)", " (u)"))}{Pick("", "", " on delete cascade", " on update cascade", " on delete set null")}");
        if (P(14) && !adding) sb.Append($" index ix{uniq++}{Pick("", " unique")}{Clus()}");
        return sb.ToString();
    }
    string Element(bool adding) => (r.Next(adding ? 4 : 6) is var e && e == 0 && !Key(1) ? 1 : e) switch
    {
        0 => $"{Nm("pk")}primary key{Clus()} ({List(3, true)}){With()}", 1 => $"{Nm("uq")}unique{Clus()} ({List(3, true)}){With()}", 2 => $"{Nm("ck")}check ({Cond()})",
        3 => $"{Nm("fk")}foreign key ({List(2, false)}) references par{Pick("", " (id)", " (a, b)", " (u)", " (b, a)")}{Pick("", "", " on delete cascade", " on delete no action on update cascade", " on delete set default")}",
        _ => $"index ix{(P(20) ? 0 : uniq++)}{Pick("", " unique")}{Clus()} ({List(3, true)}){(P(4) ? $" include ({List(2, false)})" : "")}{(P(5) ? $" where {Filter()}" : "")}{With()}",
    };
    var parts = new List<string>(); for (var i = 0; i < 2 + r.Next(5); i++) parts.Add(Column(false)); for (var i = 0; i < r.Next(4); i++) parts.Insert(P(4) ? r.Next(parts.Count) : parts.Count, Element(false));
    var script = new List<string> { $"create table {(P(4) ? "dbo." : "")}{t} ({string.Join(", ", parts)})" };
    for (var i = 0; i < 1 + r.Next(5); i++)
        script.Add(r.Next(9) switch
        {
            0 => $"alter table {t} add {Column(true)}", 1 => $"alter table {t} add {Column(true)}, {Column(true)}", 2 => $"alter table {t} {Pick("", "with check ", "with nocheck ")}add {Element(true)}", 3 => $"alter table {t} drop column {Col()}",
            4 => $"alter table {t} alter column {Col()} {types[r.Next(types.Length)]}{Pick("", " not null", " null")}", 5 => $"create {Pick("", "unique ")}{Pick("", "clustered ", "nonclustered ")}index jx{seed}_{i} on {t} ({List(3, true)}){(P(3) ? $" include ({List(2, false)})" : "")}{(P(4) ? $" where {Cond()}" : "")}{With()}",
            6 => $"alter table {t} add {Nm("df")}{Def()} for {Col()}", 7 => $"alter table {t} drop constraint {Pick("pk", "uq", "ck", "df", "fk")}{seed}_{r.Next(Math.Max(1, uniq))}", _ => $"drop index ix{r.Next(Math.Max(1, uniq))} on {t}",
        });
    if (Environment.GetEnvironmentVariable("ROWS") == "1" && !wild)
    {
        // rows before the alterations and between them: what each refuses, keeps and backfills
        string Val(string type) => P(7) ? "null" : type switch { "int" or "bigint" or "smallint" or "money" or "real" or "float" => r.Next(0, 6).ToString(), "bit" => r.Next(2).ToString(), "decimal(9, 2)" => r.Next(0, 6) + ".5", "date" => $"'2020010{1 + r.Next(5)}'", "datetime2(3)" => $"'2020-01-0{1 + r.Next(5)}T10:00:00'", "time(2)" => $"'1{r.Next(5)}:00'", "uniqueidentifier" => $"'0000000{r.Next(4)}-0000-0000-0000-000000000000'", "varbinary(16)" => $"0x0{r.Next(6)}", "xml" => $"'<a>{r.Next(3)}</a>'", _ => $"'{Pick("a", "b", "x", "Y", "5", "7", "3")}'" };
        string Insert() { var some = declared.Where(d => d.Type != "rowversion" && !d.Ident && !P(5)).DistinctBy(d => d.Name.ToLowerInvariant()).ToList(); return some.Count == 0 ? $"insert {t} default values" : $"insert {t} ({string.Join(", ", some.Select(d => d.Name))}) values {string.Join(", ", Enumerable.Range(0, 1 + r.Next(3)).Select(_ => "(" + string.Join(", ", some.Select(d => Val(d.Type))) + ")"))}"; }
        var with = new List<string> { script[0] };
        for (var i = 0; i < 3; i++) with.Add(Insert());
        foreach (var s in script.Skip(1)) { with.Add(s); if (P(2)) with.Add(Insert()); if (P(4) && declared.Count > 0) { var d = declared[r.Next(declared.Count)]; if (d.Type != "rowversion" && !d.Ident) with.Add($"update {t} set {d.Name} = {Val(d.Type)}" + (P(2) ? $" where {declared[r.Next(declared.Count)].Name} is not null" : "")); } if (P(6) && declared.Count > 0) { var d = declared[r.Next(declared.Count)]; if (d.Type is not ("rowversion" or "xml")) with.Add($"delete from {t} where {d.Name} = {Val(d.Type)}"); } }
        script = with;
    }
    var created = false;
    for (var i = 0; i < script.Count; i++)
    {
        statements++; var (x, y) = (Run(real, script[i], t), Run(sim, script[i], t));
        if (i == 0) created = !x.StartsWith('!'); if (!x.StartsWith('!')) ok++;
        if (x.StartsWith('!') && y.StartsWith('!') && !x.StartsWith("!CLOSED") && !y.StartsWith("!CLOSED")) { if (Short(x) != Short(y)) refusals++; if (!created) break; continue; }
        if (x != y)
        {
            differ++; var (xl, yl) = (x.Split('\n'), y.Split('\n')); var at = 0; while (at < xl.Length && at < yl.Length && xl[at] == yl[at]) at++;
            var (a, b) = (at < xl.Length ? xl[at] : "-", at < yl.Length ? yl[at] : "-"); var key = string.Join(' ', script[i].Split(' ').Take(i == 0 ? 1 : 4).Where(z => !z.Contains(t))) + " | " + Short(a) + " / " + Short(b);
            var line = $"seed {seed} #{i}\n      {string.Join("\n      ", script.Take(i + 1))}\n      real {a}\n      sim  {b}"; groups[key] = groups.TryGetValue(key, out var g) ? (g.N + 1, g.First) : (1, line); break;
        }
        if (!created) break;
    }
    if (created && Environment.GetEnvironmentVariable("CAT") == "1")
    {
        // what tools read of the finished table: INFORMATION_SCHEMA, the sp_ procedures and the narrower views
        (string, string)[] reads = [
            ("IS.COLUMNS", $"select * from information_schema.columns where table_name = '{t}' order by ordinal_position"), ("IS.TABLE_CONSTRAINTS", $"select * from information_schema.table_constraints where table_name = '{t}'"), ("IS.CONSTRAINT_COLUMN_USAGE", $"select * from information_schema.constraint_column_usage where table_name = '{t}'"), ("IS.KEY_COLUMN_USAGE", $"select * from information_schema.key_column_usage where table_name = '{t}'"), ("IS.REFERENTIAL", $"select r.* from information_schema.referential_constraints r join information_schema.table_constraints c on c.constraint_name = r.constraint_name where c.table_name = '{t}'"), ("IS.CHECK", $"select k.* from information_schema.check_constraints k join information_schema.table_constraints c on c.constraint_name = k.constraint_name where c.table_name = '{t}'"),
            ("sp_columns", $"exec sp_columns '{t}'"), ("sp_columns_100", $"exec sp_columns_100 '{t}', @ODBCVer = 3"), ("sp_pkeys", $"exec sp_pkeys '{t}'"), ("sp_fkeys", $"exec sp_fkeys @fktable_name = '{t}'"), ("sp_special_columns", $"exec sp_special_columns '{t}'"), ("sp_special_columns_ver", $"exec sp_special_columns '{t}', @col_type = 'V'"), ("sp_statistics", $"exec sp_statistics '{t}'"), ("sp_helpindex", $"exec sp_helpindex '{t}'"), ("sp_helpconstraint", $"exec sp_helpconstraint '{t}', 'nomsg'"), ("sp_help", $"exec sp_help '{t}'"),
            ("sys.columns", $"select name, is_nullable, is_rowguidcol, is_filestream, is_replicated, is_xml_document, xml_collection_id, is_column_set, generated_always_type, encryption_type, is_hidden, is_masked, graph_type, is_data_deletion_filter_column, system_type_id, user_type_id, max_length, case when default_object_id > 0 then 1 else 0 end, rule_object_id from sys.columns where object_id = object_id('{t}') order by column_id"), ("sys.identity_columns", $"select name, column_id, seed_value, increment_value, last_value, is_not_for_replication from sys.identity_columns where object_id = object_id('{t}')"), ("sys.tables", $"select name, type, lob_data_space_id, max_column_id_used, lock_on_bulk_load, uses_ansi_nulls, large_value_types_out_of_row, text_in_row_limit, lock_escalation_desc, durability_desc, temporal_type_desc, has_replication_filter from sys.tables where object_id = object_id('{t}')"),
            ("sys.indexes", $"select name, index_id, type, is_unique, is_primary_key, is_unique_constraint, fill_factor, is_padded, is_disabled, is_hypothetical, allow_row_locks, allow_page_locks, has_filter, compression_delay, suppress_dup_key_messages, auto_created, optimize_for_sequential_key from sys.indexes where object_id = object_id('{t}') order by index_id"), ("sys.key_constraints", $"select name, type, type_desc, unique_index_id, is_system_named, is_enforced from sys.key_constraints where parent_object_id = object_id('{t}')"), ("sys.partitions", $"select index_id, partition_number, data_compression_desc from sys.partitions where object_id = object_id('{t}') order by index_id"), ("sys.allocation_units", $"select p.index_id, a.type_desc from sys.partitions p join sys.allocation_units a on a.container_id = p.hobt_id where p.object_id = object_id('{t}') order by 1, 2"), ("sysindexes", $"select name, indid, status, keycnt, minlen, xmaxlen, origfillfactor from sysindexes where id = object_id('{t}') order by indid"), ("syscolumns", $"select name, xtype, typestat, xusertype, length, xprec, xscale, colid, xoffset, bitpos, colstat, status, type, usertype, prec, scale, iscomputed, isoutparam, isnullable, collation from syscolumns where id = object_id('{t}') order by colid"), ("sysobjects", $"select name, xtype, uid, info, status, category, type, userstat, sysstat, indexdel, cache from sysobjects where id = object_id('{t}')"),
            ("describe", $"exec sp_describe_first_result_set N'select * from {t}'"), ("describe browse", $"exec sp_describe_first_result_set N'select * from {t}', null, 1"), ("dm_describe", $"select name, is_nullable, system_type_name, max_length, precision, scale, collation_name, is_identity_column, is_updateable, is_computed_column, error_number from sys.dm_exec_describe_first_result_set(N'select * from {t}', null, 0)"),
            ("COLUMNPROPERTY", $"select name, columnproperty(object_id, name, 'AllowsNull'), columnproperty(object_id, name, 'IsIdentity'), columnproperty(object_id, name, 'IsComputed'), columnproperty(object_id, name, 'IsDeterministic'), columnproperty(object_id, name, 'IsPrecise'), columnproperty(object_id, name, 'IsIndexable'), columnproperty(object_id, name, 'IsSystemVerified'), columnproperty(object_id, name, 'Precision'), columnproperty(object_id, name, 'Scale'), columnproperty(object_id, name, 'CharMaxLen'), columnproperty(object_id, name, 'UsesAnsiTrim'), columnproperty(object_id, name, 'IsRowGuidCol'), columnproperty(object_id, name, 'UserDataAccess'), columnproperty(object_id, name, 'SystemDataAccess') from sys.columns where object_id = object_id('{t}') order by column_id"),
            ("OBJECTPROPERTY", "select " + string.Join(", ", "TableHasActiveFulltextIndex TableHasCheckCnst TableHasClustIndex TableHasDefaultCnst TableHasForeignKey TableHasForeignRef TableHasIdentity TableHasIndex TableHasInsertTrigger TableHasNonclustIndex TableHasPrimaryKey TableHasRowGuidCol TableHasTextImage TableHasTimestamp TableHasUniqueCnst TableHasVarDecimalStorageFormat TableTextInRowLimit TableIsFake TableIsPinned IsUserTable IsMSShipped".Split(' ').Select(p => $"objectproperty(object_id('{t}'), '{p}') {p}"))), ("INDEXPROPERTY", $"select index_id, " + string.Join(", ", "IndexDepth IndexFillFactor IndexID IsAutoStatistics IsClustered IsDisabled IsFulltextKey IsHypothetical IsPadIndex IsPageLockDisallowed IsRowLockDisallowed IsStatistics IsUnique".Split(' ').Select(p => $"indexproperty(object_id, name, '{p}') {p}")) + $" from sys.indexes where object_id = object_id('{t}') and name is not null order by index_id"),
            ("sql_dependencies", $"select referencing_minor_id, referenced_class_desc, referenced_minor_id, referenced_entity_name, is_schema_bound_reference, is_caller_dependent, is_ambiguous from sys.sql_expression_dependencies where referencing_id in (select object_id from sys.objects where object_id = object_id('{t}') or parent_object_id = object_id('{t}')) order by 1, 3"), ("sys.stats", $"select name, stats_id, auto_created, user_created, no_recompute, has_filter from sys.stats where object_id = object_id('{t}') and auto_created = 0 order by stats_id")];
        foreach (var (name, sql) in reads)
        {
            statements++; var (x, y) = (Read(real, sql), Read(sim, sql)); if (x == y) continue;
            differ++; var (xl, yl) = (x.Split('\n'), y.Split('\n')); var at = 0; while (at < xl.Length && at < yl.Length && xl[at] == yl[at]) at++; var (a, b) = (at < xl.Length ? xl[at] : "-", at < yl.Length ? yl[at] : "-");
            var (af, bf) = (a.Split('|'), b.Split('|')); var fields = af.Length == bf.Length ? string.Join(",", Enumerable.Range(0, af.Length).Where(i => af[i] != bf[i]).Select(i => af[i].Split('=')[0])) : "rows"; var key = $"{name} [{fields}]";
            var line = $"seed {seed}\n      {string.Join("\n      ", script)}\n      real {a}\n      sim  {b}"; if (!groups.TryGetValue(key, out var g)) groups[key] = (1, line); else groups[key] = (g.N + 1, line.Length < g.First.Length ? line : g.First);
        }
    }
    foreach (var c in new[] { real, sim }) try { using var k = c.CreateCommand(); k.CommandText = "drop table if exists " + t; k.ExecuteNonQuery(); } catch (SqlException e) { Console.WriteLine($"drop {t}: {e.Message}"); }
}
foreach (var (k, g) in groups.OrderByDescending(z => z.Value.N).Take(show)) Console.WriteLine($"{g.N,4} {k}\n      {g.First}");
Console.WriteLine($"asked {statements}, accepted {ok}, differ {differ}, refused with another first number {refusals}, {groups.Count} groups");
static string Read(SqlConnection c, string sql)
{
    try
    {
        using var k = c.CreateCommand(); k.CommandText = sql; using var d = k.ExecuteReader(); var l = new List<string>(); var set = 0;
        do { var rows = new List<string>(); while (d.Read()) rows.Add(string.Join("|", Enumerable.Range(0, d.FieldCount).Select(i => $"{set}.{d.GetName(i)}={(d.IsDBNull(i) ? "~" : d.GetValue(i) is byte[] z ? Convert.ToHexString(z) : d.GetValue(i))}"))); if (!sql.Contains("order by")) rows.Sort(StringComparer.Ordinal); l.AddRange(rows); set++; } while (d.NextResult());
        return System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(string.Join("\n", l), "__[0-9A-F]{8,16}", "__X"), @"(zz_fuzz|simulated)|\d{1,2}/\d{1,2}/20\d\d \d\d:\d\d:\d\d", "#");
    }
    catch (SqlException e) { if (c.State != System.Data.ConnectionState.Open) c.Open(); return "!" + e.Number + " " + e.Message.Split('\n')[0]; }
}
static string Short(string s) => s.StartsWith('!') ? string.Join(' ', s.Split(' ').Take(2)) : s.Split(' ')[0];
static string Run(SqlConnection c, string sql, string t)
{
    try { using var k = c.CreateCommand(); k.CommandText = sql; k.ExecuteNonQuery(); }
    catch (SqlException e) when (e.Class >= 20 || c.State != System.Data.ConnectionState.Open) { if (c.State != System.Data.ConnectionState.Open) c.Open(); return "!CLOSED " + e.Number + " " + e.Class + " " + e.Message.Split('\n')[0]; }
    catch (SqlException e) { return "!" + string.Join(" ! ", e.Errors.Cast<SqlError>().Where(z => z.Class > 10).Select(z => $"{z.Number} {z.State} {System.Text.RegularExpressions.Regex.Replace(z.Message, "__[0-9A-F]{8,16}", "__X")}")); }
    using var q = c.CreateCommand(); q.CommandText = $"""
        select 'col', c.name, c.column_id, type_name(c.user_type_id), c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed, c.is_sparse, c.collation_name, c.is_ansi_padded from sys.columns c where object_id = object_id('{t}') order by c.column_id;
        select 'cmp', name, definition, is_persisted from sys.computed_columns where object_id = object_id('{t}') order by column_id;
        select 'ix', case when k.is_system_named = 1 then '(auto)' else i.name end, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, i.ignore_dup_key, i.fill_factor, i.is_padded, i.has_filter, i.filter_definition from sys.indexes i left join sys.key_constraints k on k.parent_object_id = i.object_id and k.unique_index_id = i.index_id where i.object_id = object_id('{t}') order by i.index_id;
        select 'ic', index_id, index_column_id, col_name(object_id, column_id), key_ordinal, is_descending_key, is_included_column from sys.index_columns where object_id = object_id('{t}') order by index_id, index_column_id;
        select 'ck', case when is_system_named = 1 then '(auto)' else name end n, definition, is_not_trusted, is_disabled, parent_column_id from sys.check_constraints where parent_object_id = object_id('{t}') order by definition, n;
        select 'df', case when is_system_named = 1 then '(auto)' else name end n, definition, parent_column_id from sys.default_constraints where parent_object_id = object_id('{t}') order by parent_column_id;
        select 'fk', case when f.is_system_named = 1 then '(auto)' else f.name end n, f.delete_referential_action_desc, f.update_referential_action_desc, f.is_not_trusted, f.key_index_id, col_name(c.parent_object_id, c.parent_column_id) p, col_name(c.referenced_object_id, c.referenced_column_id) r from sys.foreign_keys f join sys.foreign_key_columns c on c.constraint_object_id = f.object_id where f.parent_object_id = object_id('{t}') order by p, r, n, c.constraint_column_id;
        """ + (Environment.GetEnvironmentVariable("ROWS") == "1" ? $" if object_id('{t}') is not null begin declare @q nvarchar(max) = (select string_agg(cast(case when type_name(system_type_id) = 'timestamp' then 'case when ' + quotename(name) + ' is null then 0 else 1 end' when type_name(system_type_id) in ('float', 'real') then 'convert(varchar(40), ' + quotename(name) + ')' else 'convert(nvarchar(80), ' + quotename(name) + ')' end as nvarchar(max)), ', ') within group (order by column_id) from sys.columns where object_id = object_id('{t}') and not (is_computed = 1 and 1 = 0)); set @q = 'select ''row'', ' + @q + ' from {t}'; exec (@q); select 'n', @@rowcount end" : "");
    try { using var d = q.ExecuteReader(); var l = new List<string>(); do while (d.Read()) l.Add(string.Join(" ", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : d.GetValue(i).ToString()))); while (d.NextResult()); var rows = l.Where(z => z.StartsWith("row ")).Order(StringComparer.Ordinal); return string.Join('\n', l.Where(z => !z.StartsWith("row ")).Concat(rows)); }
    catch (SqlException e) { return "?" + e.Number + " " + e.Message; }
}
