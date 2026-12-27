using System.Collections.Concurrent;
using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Sessions changing one table's definition at once, or a database's
/// principals and permissions, beside others reading the catalog: a change
/// waits for another without deadlocking with it and finds the table as that
/// one left it, a rollback takes back its own changes alone, and a catalog read
/// never fails for a change under way. What each pair of changes finds is
/// compared with real by <c>tools/concurrency/scenarios/definitions.txt</c>.
/// </summary>
[TestClass]
public sealed class ConcurrentDefinitionTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Table = """
        create table p (id int not null primary key);
        create table t (id int not null primary key, a int not null, b int null, x xml null, s varchar(20) null, m int null);
        insert p select value from generate_series(1, 50);
        insert t select value, value, value, '<a/>', 'x', 1 from generate_series(1, 50);
        """;

    private static readonly string[][] Changes =
    [
        ["alter table t add constraint ck check (a > 0)", "alter table t drop constraint ck"],
        ["alter table t add constraint fk foreign key (b) references p (id)", "alter table t drop constraint fk"],
        ["create index ix on t (b) include (s)", "alter index ix on t rebuild", "drop index ix on t"],
        ["alter table t add z int null default 3 with values", "declare @n sysname = (select name from sys.default_constraints where parent_object_id = object_id('t')); exec('alter table t drop constraint ' + @n)", "alter table t drop column z"],
        ["exec('create trigger tr on t for insert as return')", "disable trigger tr on t", "drop trigger tr"],
        ["create statistics st on t (b)", "drop statistics t.st"],
        ["create primary xml index xp on t (x)", "drop index xp on t"],
        ["exec sp_rename 't.m', 'n', 'COLUMN'", "exec sp_rename 't.n', 'm', 'COLUMN'"],
    ];

    private static readonly string[][] Others =
    [
        ["create user u without login", "grant select on t to u", "alter role db_datareader add member u", "revoke select on t from u", "drop user u"],
        ["exec('create schema q')", "create sequence q.n", "drop sequence q.n", "drop schema q"],
        ["drop table if exists d", "create table d (i int primary key, j int unique check (j > 0))", "drop table d"],
        ["exec('create view v with schemabinding as select id, a from dbo.t')", "create unique clustered index cv on v (id)", "drop view v"],
        ["create login l with password = 'x', check_policy = off", "alter server role dbcreator add member l", "drop login l"],
    ];

    private static void Run(DbConnection connection, string sql) => _ = connection.CreateCommand(sql).ExecuteNonQuery();

    /// <summary>
    /// Two sessions each change the table and put it back, over and over. Each
    /// statement once kept the Sch-S of its lookup as it asked for the Sch-M,
    /// and two of them deadlocked on that; of what each waited for, the second
    /// had read the list of indexes before the first changed it.
    /// </summary>
    [TestMethod]
    public void TwoSessionsChangingOneTable_NeverDeadlock()
    {
        for (var first = 0; first < Changes.Length; first++)
        {
            for (var second = first + 1; second < Changes.Length; second++)
            {
                var simulation = new Simulation();
                _ = simulation.ExecuteNonQuery(Table);
                AreEqual("", Together(simulation, 12, Changes[first], Changes[second]), $"{Changes[first][0]} beside {Changes[second][0]}");
            }
        }
    }

    /// <summary>Two sessions each drop the table if it is there and create it: neither holds its name as it waits for the table.</summary>
    [TestMethod]
    public void TwoSessionsReplacingOneTable_NeverDeadlock()
    {
        var simulation = new Simulation();
        string[] replaces = ["drop table if exists d", "create table d (i int primary key)", "drop table d"];
        AreEqual("", Together(simulation, 200, replaces, replaces, ignoring: [2714, 3701]));
    }

    // Runs each session's statements in turn, so many times over, and answers what failed.
    private static string Together(Simulation simulation, int times, string[] first, string[] second, params int[] ignoring)
    {
        var failures = new ConcurrentQueue<string>();
        Thread[] sessions = [.. new[] { first, second }.Select(statements => new Thread(() =>
        {
            using var connection = simulation.CreateOpenConnection();
            for (var i = 0; i < times; i++)
            {
                foreach (var statement in statements)
                {
                    try
                    {
                        Run(connection, statement);
                    }
                    catch (SimulatedSqlException refused) when (Array.IndexOf(ignoring, refused.Number) >= 0)
                    {
                    }
                    catch (Exception failure)
                    {
                        failures.Enqueue($"{statement}: {failure.GetType().Name} {failure.Message}");
                    }
                }
            }
        }))];
        foreach (var session in sessions)
            session.Start();
        foreach (var session in sessions)
            session.Join();
        return string.Join('\n', failures.Distinct());
    }

    /// <summary>
    /// Every catalog view read, over and over, beside sessions changing the
    /// table, principals, schemas and logins. A list changed under its reader
    /// once failed the read, "Collection was modified" among the ways, and an
    /// <c>INSERT</c>, a <c>CREATE SCHEMA</c> or a <c>DROP</c> as well.
    /// </summary>
    [TestMethod]
    public void CatalogReads_BesideChanges_NeverFail()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Table);
        var views = new List<string>();
        using (var reader = simulation.ExecuteReader("select concat(schema_name(schema_id), '.', name) from sys.all_views"))
        {
            while (reader.Read())
                views.Add(reader.GetString(0));
        }
        var failures = new ConcurrentQueue<string>();
        using var changed = new ManualResetEventSlim();
        Thread[] changers = [.. Changes.Concat(Others).Chunk(5).Select(sets => new Thread(() =>
        {
            using var connection = simulation.CreateOpenConnection();
            for (var i = 0; i < 25; i++)
            {
                foreach (var statement in sets.SelectMany(static set => set))
                    Attempt(connection, statement);
            }
        }))];
        Thread[] readers = [.. Enumerable.Range(0, 3).Select(seed => new Thread(() =>
        {
            using var connection = simulation.CreateOpenConnection();
            var random = new Random(seed);
            while (!changed.IsSet)
                Attempt(connection, $"select * from {views[random.Next(views.Count)]}");
        }))];
        foreach (var thread in changers.Concat(readers))
            thread.Start();
        foreach (var thread in changers)
            thread.Join();
        changed.Set();
        foreach (var thread in readers)
            thread.Join();
        AreEqual("", string.Join('\n', failures.Distinct()));

        void Attempt(DbConnection connection, string sql)
        {
            try
            {
                using var reader = connection.CreateCommand(sql).ExecuteReader();
                do
                {
                    while (reader.Read())
                    {
                    }
                }
                while (reader.NextResult());
            }
            catch (Exception failure)
            {
                failures.Enqueue($"{sql}: {failure.GetType().Name} {failure.Message}");
            }
        }
    }

    /// <summary>
    /// The indexes are looked at once the statement has its lock: looked at
    /// before, the third took the second's place in the list, and went.
    /// </summary>
    [TestMethod]
    public async Task DropIndex_WaitingBehindAnother_DropsItsOwn()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int); create index i1 on t (a); create index i2 on t (b); create index i3 on t (a, b)");
        using var writer = simulation.CreateOpenConnection();
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(writer, "begin tran; insert t values (1, 1)");
        var firstDrop = await simulation.StartBlocked(first, "drop index i1 on t", TestContext.CancellationToken);
        var secondDrop = await simulation.StartBlocked(second, "drop index i2 on t", TestContext.CancellationToken);
        Run(writer, "commit");
        _ = await firstDrop;
        _ = await secondDrop;
        AreEqual("i3", simulation.ExecuteScalar("select string_agg(name, ',') from sys.indexes where object_id = object_id('t') and index_id > 0"));
    }

    /// <summary>
    /// The rollback's copy of the table is taken once the statement has its
    /// lock: one taken as it began to wait put back the table without what the
    /// other session's change, committed meanwhile, had added.
    /// </summary>
    [TestMethod]
    [DataRow("alter index i1 on t rebuild")]
    [DataRow("drop index i1 on t")]
    [DataRow("create index i2 on t (b)")]
    public async Task Rollback_OfAChangeThatWaited_KeepsTheOther(string change)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int); create index i1 on t (a)");
        using var writer = simulation.CreateOpenConnection();
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(writer, "begin tran; insert t values (1, 1)");
        var added = await simulation.StartBlocked(first, "alter table t add c int null constraint d default 5", TestContext.CancellationToken);
        Run(second, "begin tran");
        var changed = await simulation.StartBlocked(second, change, TestContext.CancellationToken);
        Run(writer, "commit");
        _ = await added;
        _ = await changed;
        Run(second, "rollback");
        AreEqual("a,b,c|i1", simulation.ExecuteScalar("select concat((select string_agg(name, ',') within group (order by column_id) from sys.columns where object_id = object_id('t')), '|', (select string_agg(name, ',') from sys.indexes where object_id = object_id('t') and index_id > 0))"));
    }

    /// <summary>A rollback of a security change once put back every principal, membership, permission and login as they were before it.</summary>
    [TestMethod]
    public void Rollback_OfASecurityChange_KeepsOtherSessions()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (i int); create table o (i int); create user u without login; create user v without login; create role r; create role q;
            create login mine with password = 'x', check_policy = off; create login other with password = 'x', check_policy = off
            """);
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; grant select on t to u; alter role r add member u; alter server role dbcreator add member mine");
        Run(second, "set lock_timeout 0; grant insert on o to v; alter role q add member v; alter server role bulkadmin add member other");
        Run(first, "rollback");

        AreEqual("o INSERT v", second.CreateCommand("select string_agg(concat(object_name(major_id), ' ', permission_name, ' ', user_name(grantee_principal_id)), ',') from sys.database_permissions where class = 1 and major_id > 0").ExecuteScalar());
        AreEqual("q v", second.CreateCommand("select string_agg(concat(user_name(role_principal_id), ' ', user_name(member_principal_id)), ',') from sys.database_role_members where user_name(role_principal_id) in ('r', 'q')").ExecuteScalar());
        AreEqual("bulkadmin other", second.CreateCommand("select string_agg(concat(suser_name(role_principal_id), ' ', suser_name(member_principal_id)), ',') from sys.server_role_members where suser_name(member_principal_id) in ('mine', 'other')").ExecuteScalar());
    }

    private const string Principals = """
        create table t (i int); create table o (i int); create role r; create role q;
        create user u without login; create user v without login; grant select on o to v; alter role q add member v;
        create login l with password = 'x', check_policy = off; create login m with password = 'x', check_policy = off; create server role s; create server role w;
        create role owned authorization v; create type ty from int; exec('create schema h authorization v'); create table h.x (i int); create user g without login; grant select on o to g
        """;

    /// <summary>
    /// A session waits for another's uncommitted change to the principals and
    /// permissions its own depends on; without that, the second's went through
    /// and one's rollback or commit left a member of a role that was gone, or
    /// lost a <c>REVOKE</c>. Every pair is compared with real by
    /// <c>tools/concurrency/scenarios/principals.txt</c>, but for the server's.
    /// </summary>
    [TestMethod]
    [DataRow("alter role r add member u", "drop role r")]
    [DataRow("alter role r add member u", "drop user u")]
    [DataRow("alter role r add member u", "alter role r drop member u")]
    [DataRow("grant select on t to u", "revoke select on t from u")]
    [DataRow("grant select on t to u", "grant insert on t to v")]
    [DataRow("grant select on t to u", "drop user u")]
    [DataRow("create user n without login", "create user k without login")]
    [DataRow("create user n without login", "grant select on t to n")]
    [DataRow("alter user u with name = n", "grant select on t to u")]
    [DataRow("alter user u with name = n", "grant select on t to n")]
    [DataRow("drop user u", "grant select on t to u")]
    [DataRow("grant select on t to u", "drop table t")]
    [DataRow("alter authorization on t to u", "drop user u")]
    [DataRow("alter authorization on role::r to u", "drop user u")]
    [DataRow("alter authorization on type::ty to u", "drop user u")]
    [DataRow("alter authorization on schema::h to u", "drop user u")]
    [DataRow("alter authorization on schema::h to u", "alter authorization on schema::h to dbo")]
    [DataRow("alter authorization on type::ty to u", "alter authorization on type::ty to v")]
    [DataRow("alter authorization on schema::h to dbo", "drop user v")]
    [DataRow("alter authorization on role::owned to dbo", "drop user v")]
    [DataRow("create role n authorization u", "drop user u")]
    [DataRow("exec('create schema n authorization u')", "drop user u")]
    [DataRow("exec('create schema n')", "exec('create schema n')")]
    [DataRow("drop table h.x; drop schema h", "create table h.n (i int)")]
    [DataRow("create table h.n (i int)", "drop schema h")]
    [DataRow("grant select on schema::h to u", "drop schema h")]
    [DataRow("alter schema dbo transfer h.x", "drop schema h")]
    [DataRow("drop table h.x", "drop schema h")]
    [DataRow("insert h.x values (1)", "alter authorization on schema::h to dbo")]
    [DataRow("alter authorization on schema::h to dbo", "insert h.x values (1)")]
    [DataRow("grant select on schema::h to u", "alter schema h transfer dbo.t")]
    [DataRow("create type h.n from int", "alter schema dbo transfer type::h.n")]
    [DataRow("exec('create schema n')", "alter schema n transfer dbo.t")]
    [DataRow("drop user g", "alter schema h transfer dbo.o")]
    [DataRow("grant impersonate on user::v to u", "alter role r add member v")]
    [DataRow("alter user v with name = n", "alter role q add member v")]
    [DataRow("drop user u", "drop table t; create table t (i int); grant select on t to u")]
    [DataRow("alter server role s add member l", "drop server role s")]
    [DataRow("exec('use master; alter authorization on server role::s to l')", "drop login l")]
    [DataRow("alter server role s add member l", "drop login l")]
    [DataRow("exec('use master; grant view server state to l')", "exec('use master; revoke view server state from l')")]
    [DataRow("drop login l", "alter server role s add member l")]
    [DataRow("alter login l disable", "drop login l")]
    [DataRow("create login n with password = 'x', check_policy = off", "drop login n")]
    public void SecurityChange_WaitsForAnother(string held, string change)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Principals);
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; " + held);
        // On its own: a batch looks its tables up before it runs.
        Run(second, "set lock_timeout 0");
        AreEqual(1222, ThrowsExactly<SimulatedSqlException>(() => Run(second, change)).Number);
        Run(first, "rollback");
        AreEqual(0, second.CreateCommand("select count(*) from sys.dm_tran_locks where request_session_id <> @@spid and resource_type <> 'DATABASE'").ExecuteScalar());
    }

    /// <summary>What another session's change doesn't touch goes on, reading uncommitted goes on past anything, and a transaction reads its own.</summary>
    [TestMethod]
    [DataRow("alter role r add member u", "alter role q add member u2")]
    [DataRow("grant select on t to u", "grant select on o to u2")]
    [DataRow("grant select on t to u", "select * from t")]
    [DataRow("alter role r add member u", "select count(*) from sys.tables")]
    [DataRow("create user n without login", "set transaction isolation level read uncommitted; select count(*) from sys.database_principals")]
    [DataRow("alter server role s add member l", "alter server role w add member m")]
    [DataRow("alter authorization on schema::h to dbo", "exec('create schema other')")]
    [DataRow("grant select on schema::h to u", "create table h.n (i int)")]
    [DataRow("exec('create schema n authorization u')", "exec('create schema k authorization u')")]
    [DataRow("grant impersonate on user::v to u", "grant select on o to v")]
    public void SecurityChange_LetsOthersBe(string held, string other)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Principals + "; create user u2 without login");
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; " + held);
        Run(second, "set lock_timeout 0; " + other);
        Run(first, "select count(*) from sys.database_principals; select count(*) from sys.database_permissions; select count(*) from sys.database_role_members; select count(*) from sys.server_principals; select count(*) from sys.server_role_members; rollback");
    }

    /// <summary>
    /// Three sessions each run random statements over the same few principals
    /// and what they own, in transactions they keep or roll back: nothing is
    /// left to a principal that isn't there, no lock stays behind, and
    /// statements alone, each its own transaction, never deadlock.
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RandomSecurityChanges_LeaveNothingToNobody(bool transactions)
    {
        for (var seed = 0; seed < 120; seed++)
        {
            var simulation = new Simulation();
            _ = simulation.ExecuteNonQuery("create table t (a int); create type ty from int; exec('create schema s'); create role r0; create role r1; create user u0 without login; create user u1 without login");
            var failures = new ConcurrentQueue<string>();
            Thread[] sessions = [.. Enumerable.Range(0, 3).Select(session => new Thread(() =>
            {
                var random = new Random((seed * 10) + session);
                using var connection = simulation.CreateOpenConnection();
                Run(connection, "set lock_timeout 5000");
                for (var i = 0; i < 6; i++)
                {
                    if (transactions)
                        _ = Attempt("begin tran");
                    for (var n = transactions ? random.Next(1, 4) : 1; n > 0; n--)
                        _ = Attempt(RandomSecurityChange(random));
                    if (transactions)
                        _ = Attempt("if @@trancount > 0 " + (random.Next(3) == 0 ? "rollback" : "commit"));
                }

                bool Attempt(string sql)
                {
                    try
                    {
                        Run(connection, sql);
                        return true;
                    }
                    catch (SimulatedSqlException refused) when (refused.Number != 1222 && (transactions || refused.Number != 1205))
                    {
                        return false;
                    }
                    catch (Exception failure)
                    {
                        failures.Enqueue($"{sql}: {failure.Message}");
                        return false;
                    }
                }
            }))];
            foreach (var session in sessions)
                session.Start();
            foreach (var session in sessions)
                session.Join();

            IsEmpty(failures, $"seed {seed}: {string.Join('\n', failures)}");
            AreEqual("0 0 0 0 0 0", simulation.ExecuteScalar("""
                select concat(
                    (select count(*) from sys.schemas where user_name(principal_id) is null), ' ',
                    (select count(*) from sys.database_principals where type = 'R' and user_name(owning_principal_id) is null), ' ',
                    (select count(*) from sys.types where principal_id is not null and user_name(principal_id) is null) + (select count(*) from sys.tables where principal_id is not null and user_name(principal_id) is null), ' ',
                    (select count(*) from sys.database_role_members where user_name(role_principal_id) is null or user_name(member_principal_id) is null), ' ',
                    (select count(*) from sys.database_permissions where user_name(grantee_principal_id) is null or user_name(grantor_principal_id) is null
                        or (class = 4 and user_name(major_id) is null) or (class = 3 and schema_name(major_id) is null) or (class = 6 and type_name(major_id) is null)), ' ',
                    (select count(*) from sys.dm_tran_locks where request_session_id <> @@spid and resource_type <> 'DATABASE'))
                """), $"seed {seed}");
        }
    }

    private static string RandomSecurityChange(Random random)
    {
        string User() => "u" + random.Next(3);
        string Role() => "r" + random.Next(3);
        string Principal() => random.Next(2) == 0 ? User() : Role();
        var on = random.GetItems(["select on t", "select on schema::s", "references on type::ty", $"impersonate on user::{User()}", $"alter on role::{Role()}", "create table"], 1)[0];
        return random.Next(15) switch
        {
            0 or 1 => $"grant {on} to {Principal()}",
            2 => $"deny {on} to {Principal()} cascade",
            3 => $"revoke {on} from {Principal()} cascade",
            4 => $"create user {User()} without login",
            5 => $"drop user {User()}",
            6 => $"alter user {User()} with name = {User()}",
            7 => $"create role {Role()} authorization {Principal()}",
            8 => $"drop role {Role()}",
            9 => $"alter role {Role()} add member {Principal()}",
            10 => $"alter role {Role()} drop member {Principal()}",
            11 => $"alter authorization on {random.GetItems(["schema::s", "t", "type::ty", "role::" + Role()], 1)[0]} to {Principal()}",
            12 => random.GetItems(["alter authorization on schema::s to dbo", "alter authorization on t to schema owner", "alter authorization on type::ty to schema owner"], 1)[0],
            _ => random.GetItems(["exec('create schema s')", "drop schema s", "create type ty from int", "drop type ty", "alter schema s transfer type::dbo.ty", "alter schema dbo transfer type::s.ty", "alter schema s transfer dbo.t", "alter schema dbo transfer s.t"], 1)[0],
        };
    }

    /// <summary>
    /// What another session's open transaction has taken out of a schema, or
    /// put into one it only created, isn't lost with the schema: the drop and
    /// the transfer wait, and find what the rollback left.
    /// </summary>
    [TestMethod]
    [DataRow("create table s.o (i int); insert s.o values (7)", "drop table s.o", "drop schema s", "s.o")]
    [DataRow("create table s.o (i int); insert s.o values (7)", "alter schema dbo transfer s.o", "drop schema s", "s.o")]
    [DataRow("create view s.o as select 7 i", "drop view s.o", "drop schema s", "s.o")]
    [DataRow("create table dbo.o (i int); insert dbo.o values (7)", "create schema n", "alter schema n transfer dbo.o", "dbo.o")]
    [DataRow("create view dbo.o as select 7 i", "create schema n", "alter schema n transfer dbo.o", "dbo.o")]
    public async Task Rollback_BesideAChangeOfTheSchema_KeepsWhatItHeld(string create, string held, string change, string kept)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create schema s", create);
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran");
        Run(first, held);
        var changing = await simulation.StartBlocked(second, change, TestContext.CancellationToken);
        Run(first, "rollback");
        _ = await ThrowsAsync<SimulatedSqlException>(() => changing);
        AreEqual(7, simulation.ExecuteScalar($"select i from {kept}"));
    }

    /// <summary>A session waiting to drop a certificate keeps no other from making one: it waits before it enters the key store.</summary>
    [TestMethod]
    [DataRow("drop certificate c")]
    [DataRow("alter authorization on certificate::c to u")]
    public async Task ChangeOfAKey_WaitsOutsideTheKeyStore(string change)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create user u without login; create master key encryption by password = 'P@ss1word!'; create certificate c with subject = 's'");
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; grant control on certificate::c to u");
        var changing = await simulation.StartBlocked(second, change, TestContext.CancellationToken);
        Run(first, "create certificate d with subject = 's'; commit");
        _ = await changing;
    }

    /// <summary>A session making a user or reading the permissions waits for the grants open as it asks, not for the ones that keep coming.</summary>
    [TestMethod]
    [DataRow("create user n without login")]
    [DataRow("select count(*) from sys.database_permissions")]
    public void LookAtSecurity_IsNotStarvedByNewGrants(string look)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create user u without login; create table t0 (i int); create table t1 (i int); create table t2 (i int); create table t3 (i int)");
        var done = false;
        Thread[] sessions = [.. Enumerable.Range(0, 4).Select(session => new Thread(() =>
        {
            using var connection = simulation.CreateOpenConnection();
            while (!Volatile.Read(ref done))
            {
                Run(connection, $"begin tran; grant select on t{session} to u");
                Thread.Sleep(5);
                Run(connection, "rollback");
            }
        }))];
        foreach (var session in sessions)
            session.Start();
        try
        {
            using var connection = simulation.CreateOpenConnection();
            Thread.Sleep(20);
            Run(connection, "set lock_timeout 10000; " + look);
        }
        finally
        {
            Volatile.Write(ref done, true);
            foreach (var session in sessions)
                session.Join();
        }
    }

    /// <summary>What a principal may do isn't settled while a change to what it holds is uncommitted.</summary>
    [TestMethod]
    [DataRow("revoke select on o from v")]
    [DataRow("alter role q drop member v")]
    [DataRow("deny select to v")]
    public void PermissionCheck_WaitsForAChangeToItsPrincipals(string change)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Principals);
        using var changer = simulation.CreateOpenConnection();
        using var restricted = simulation.CreateOpenConnection();
        Run(restricted, "execute as user = 'v'; set lock_timeout 0; select * from o");
        Run(changer, "begin tran; " + change);
        AreEqual(1222, ThrowsExactly<SimulatedSqlException>(() => Run(restricted, "select * from o")).Number);
        Run(changer, "rollback");
        Run(restricted, "select * from o");
    }

    /// <summary>Each of many changes once compared the whole list to take itself back.</summary>
    [TestMethod]
    public void Rollback_OfManyGrants_TakesThemAllBack()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("declare @i int = 0; while @i < 1500 begin exec('create table t' + @i + ' (i int)'); set @i += 1 end; create user u without login");
        _ = simulation.ExecuteNonQuery("begin tran; declare @i int = 0; while @i < 1500 begin exec('grant select on t' + @i + ' to u'); set @i += 1 end; rollback");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.database_permissions where class = 1 and major_id > 0"));
    }

    /// <summary>Two sessions each split a function's range: the second finds its scheme's <c>NEXT USED</c> as the first left it.</summary>
    [TestMethod]
    public void TwoSessionsSplittingOneFunction_KeepItWhole()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create partition function f (int) as range right for values (0); create partition scheme s as partition f all to ([primary]); create table t (i int not null primary key) on s (i)");
        static string[] Splits(int from) => [.. Enumerable.Range(from, 40).SelectMany(at => new[] { "alter partition scheme s next used [primary]", $"alter partition function f() split range ({at})" })];
        AreEqual("", Together(simulation, 1, Splits(1), Splits(101), ignoring: [7710, 7707]));
        AreEqual(1, simulation.ExecuteScalar("select iif(f.fanout = (select count(*) from sys.partitions where object_id = object_id('t')) and f.fanout = (select count(*) + 1 from sys.partition_range_values), 1, 0) from sys.partition_functions f"));
    }

    /// <summary>Two sessions each make and drop statistics of the table, the same one among them.</summary>
    [TestMethod]
    public void TwoSessionsMakingStatistics_MakeEachOnce()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Table);
        string[] statistics = ["create statistics st on t (b)", "create statistics sq on t (a)", "update statistics t", "drop statistics t.sq", "drop statistics t.st"];
        AreEqual("", Together(simulation, 200, statistics, statistics, ignoring: [1927, 3701]));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from sys.stats where object_id = object_id('t')"));
    }

    [TestMethod]
    public void Rollback_OfAlterUser_RestoresItsNameSchemaAndLogin()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create login one with password = 'x', check_policy = off; create login two with password = 'x', check_policy = off;
            create user u for login one with default_schema = dbo;
            begin tran; alter user u with name = w, login = two, default_schema = sys; rollback
            """);
        AreEqual("u dbo one", simulation.ExecuteScalar("select concat(p.name, ' ', p.default_schema_name, ' ', l.name) from sys.database_principals p join sys.server_principals l on l.sid = p.sid where p.name in ('u', 'w')"));
    }

    /// <summary>The elements before the one that fails leave nothing behind, a grant and a foreign key's place in the table it references included.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CreateSchema_ThatFails_TakesItsElementsAlong(bool inTransaction)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        Run(connection, "create table p (id int not null primary key); create user u without login");
        if (inTransaction)
            Run(connection, "begin tran");
        _ = ThrowsExactly<SimulatedSqlException>(() => Run(connection, "create schema s create table c (id int references dbo.p (id)) grant select on dbo.p to u grant select on nosuch to u"));
        if (inTransaction)
            Run(connection, "if @@trancount > 0 commit");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.database_permissions where class = 1 and major_id = object_id('p')"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.schemas where name = 's'"));
        _ = simulation.ExecuteNonQuery("drop table p");
    }

    /// <summary>A statement of several grants, one of which is refused, stores none.</summary>
    [TestMethod]
    public void Revoke_OfWhichOneIsRefused_TakesNothing()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int); create user u without login; grant select on t to u; grant update on t to u with grant option");
        _ = simulation.AssertSqlError("revoke select, update on t from u", 4611);
        AreEqual(2, simulation.ExecuteScalar("select count(*) from sys.database_permissions where class = 1 and major_id = object_id('t')"));
    }

    /// <summary>Each change holds the table to the transaction's end in the mode real's does (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create primary xml index i on t (x)", "Sch-M")]
    [DataRow("create spatial index i on t (g) with (bounding_box = (0, 0, 1, 1))", "Sch-M")]
    [DataRow("create json index i on t (j)", "Sch-M")]
    [DataRow("drop index hy on t", "Sch-M")]
    [DataRow("create index i on t (a) with statistics_only = 0", "S")]
    [DataRow("create nonclustered columnstore index i on t (a)", "S")]
    [DataRow("drop statistics t.st", "Sch-M")]
    [DataRow("exec sp_rename 't.x', 'y', 'COLUMN'", "Sch-M")]
    [DataRow("exec sp_rename 't.ix', 'iy', 'INDEX'", "Sch-M")]
    [DataRow("exec sp_rename 'ck', 'cl'", "Sch-M")]
    [DataRow("alter authorization on t to dbo", "Sch-M")]
    [DataRow("exec sp_addextendedproperty 'd', 1, 'schema', 'dbo', 'table', 't'", "Sch-M")]
    public void Change_HoldsItsTable(string change, string mode)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, x xml, g geometry, j json, constraint ck check (a > 0));
            create index ix on t (a); create index hy on t (a) with statistics_only = 0; create statistics st on t (a)
            """);
        using var connection = simulation.CreateOpenConnection();
        Run(connection, "begin tran; " + change);
        AreEqual(mode, connection.CreateCommand("select string_agg(request_mode, ',') from (select distinct request_mode from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'OBJECT' and resource_associated_entity_id = object_id('t')) l").ExecuteScalar());
    }

    /// <summary>Building any kind of index takes ALTER on the table, the lack of which reads as its absence.</summary>
    [TestMethod]
    [DataRow("create primary xml index i on t (x)")]
    [DataRow("create spatial index i on t (g) with (bounding_box = (0, 0, 1, 1))")]
    [DataRow("create json index i on t (j)")]
    [DataRow("create index i on t (id)")]
    public void AnyIndex_NeedsAlterOnItsTable(string create)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int not null primary key, x xml, g geometry, j json); create user u without login; grant select on t to u");
        _ = simulation.AssertSqlError("execute as user = 'u'; " + create, 1088);
        _ = simulation.ExecuteNonQuery("grant alter on t to u");
        _ = simulation.ExecuteNonQuery("execute as user = 'u'; " + create);
    }

    /// <summary>These list the database's objects as much as <c>sys.objects</c> does, and wait with it (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("INFORMATION_SCHEMA.TABLE_CONSTRAINTS")]
    [DataRow("INFORMATION_SCHEMA.CHECK_CONSTRAINTS")]
    [DataRow("INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS")]
    [DataRow("INFORMATION_SCHEMA.SEQUENCES")]
    [DataRow("sys.sysreferences")]
    [DataRow("sys.service_queues")]
    public void ObjectListingViews_WaitForAnUncommittedChange(string view)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        using var changer = simulation.CreateOpenConnection();
        Run(changer, "begin tran; alter table t add constraint ck check (a > 0)");
        _ = simulation.AssertSqlError($"set lock_timeout 0; select count(*) from {view}", 1222);
        Run(changer, "rollback");
        _ = simulation.ExecuteScalar($"set lock_timeout 0; select count(*) from {view}");
    }

    private const string Keys = "create user u without login; create certificate c encryption by password = 'P@ss1word!' with subject = 's'; create symmetric key k with algorithm = aes_256 encryption by password = 'P@ss1word!'; create database scoped credential d with identity = 'x'";

    /// <summary>A key, certificate or credential is one session's to change at a time, and what one is encrypted by stays (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create certificate n encryption by password = 'P@ss1word!' with subject = 's'", "drop certificate n")]
    [DataRow("create certificate n encryption by password = 'P@ss1word!' with subject = 's'", "create symmetric key m with algorithm = aes_256 encryption by certificate n")]
    [DataRow("create certificate n encryption by password = 'P@ss1word!' with subject = 's'", "select count(*) from sys.certificates")]
    [DataRow("drop certificate c", "create certificate c encryption by password = 'P@ss1word!' with subject = 's'")]
    [DataRow("drop certificate c", "select cert_id('c')")]
    [DataRow("alter certificate c remove private key", "grant control on certificate::c to u")]
    [DataRow("grant control on certificate::c to u", "drop certificate c")]
    [DataRow("create symmetric key m with algorithm = aes_256 encryption by certificate c", "drop certificate c")]
    [DataRow("create symmetric key m with algorithm = aes_256 encryption by password = 'P@ss1word!'", "alter certificate c remove private key")]
    [DataRow("open symmetric key k decryption by password = 'P@ss1word!'", "drop symmetric key k")]
    [DataRow("alter authorization on symmetric key::k to u", "open symmetric key k decryption by password = 'P@ss1word!'")]
    [DataRow("alter database scoped credential d with identity = 'y'", "drop database scoped credential d")]
    [DataRow("create type y from int; exec sp_rename 'y', 'z', 'userdatatype'", "create type z from int")]
    public void KeyChange_WaitsForAnother(string held, string change)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Keys);
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; " + held);
        Run(second, "set lock_timeout 0");
        AreEqual(1222, ThrowsExactly<SimulatedSqlException>(() => Run(second, change)).Number);
        Run(first, "rollback");
        AreEqual("0 0", second.CreateCommand("select concat((select count(*) from sys.dm_tran_locks where request_session_id <> @@spid and resource_type <> 'DATABASE'), ' ', (select count(*) from sys.certificates where name = 'n'))").ExecuteScalar());
    }

    /// <summary>A rollback takes back its own keys alone, not what others committed meanwhile.</summary>
    [TestMethod]
    public void KeyRollback_KeepsOthersChanges()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Keys);
        using var first = simulation.CreateOpenConnection();
        using var second = simulation.CreateOpenConnection();
        Run(first, "begin tran; create certificate n encryption by password = 'P@ss1word!' with subject = 's'; alter database scoped credential d with identity = 'y'");
        Run(second, "alter authorization on certificate::c to u; create certificate m encryption by password = 'P@ss1word!' with subject = 's'; drop symmetric key k");
        Run(first, "rollback");
        AreEqual("c u,m dbo|0|x", simulation.ExecuteScalar("""
            select concat((select string_agg(concat(name, ' ', user_name(principal_id)), ',') within group (order by name) from sys.certificates where name not like '#%'), '|',
                (select count(*) from sys.symmetric_keys), '|', (select credential_identity from sys.database_scoped_credentials))
            """));
    }

    /// <summary>Permissions granted beside the drop of what they are on never outlive it.</summary>
    [TestMethod]
    public void GrantBesideADrop_LeavesNoRow()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create user u without login");
        for (var round = 0; round < 300; round++)
        {
            _ = simulation.ExecuteNonQuery("create table o (i int)");
            using var first = simulation.CreateOpenConnection();
            using var second = simulation.CreateOpenConnection();
            var granting = Task.Run(() =>
            {
                try
                {
                    Run(first, "grant select on o to u");
                }
                catch (SimulatedSqlException missing) when (missing.Number == 15151)
                {
                }
            }, TestContext.CancellationToken);
            Run(second, "drop table o");
            granting.Wait(TestContext.CancellationToken);
            AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.database_permissions where class = 1 and major_id > 0"), $"round {round}");
        }
    }
}
