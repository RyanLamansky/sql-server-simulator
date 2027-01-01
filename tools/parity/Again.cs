using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SqlServerSimulator;

namespace ParityRunner;

/// <summary>
/// The scripts' reads, each played again on its connection as it stands,
/// without a parameter and with one: the plans kept of a text have to answer
/// as its first run did. Each query is also cut to a page, by a constant and by
/// a parameter, which takes other routes to as many rows.
/// </summary>
internal static partial class Transcripts
{
    /// <summary>What answers anew each time, changes something, or says how it is called.</summary>
    [GeneratedRegex("""
        \b(next\s+value|newid|newsequentialid|rand|crypt_gen_random|(get|sysdate|sysutcdate|getutc)(date|time|datetime)?\w*|current_(timestamp|date)|identity|scope_identity|dbts|rowversion|modify_date|create_date
        |sys\.\w*|dm_\w+|sp_\w+|fn_\w+|xe_\w+|insert|update|delete|merge|exec(ute)?|create|alter|drop|set|into|begin|commit|rollback|declare|open|close|deallocate|fetch|print|raiserror|throw|if|while|goto|waitfor|receive|send|use)\b
        |@@(?!trancount|language|datefirst|version|spid)
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex AnswersAnew();

    [GeneratedRegex("__#?[0-9A-F]{6,}")]
    private static partial Regex GeneratedName();

    [GeneratedRegex(@"\b\d\d/\d\d/\d{4} \d\d:\d\d:\d\d\b")]
    private static partial Regex Instant();

    /// <summary>
    /// <paramref name="answer"/> with the time it is given out of it, which a
    /// module that reads the clock tells a second later the next time.
    /// </summary>
    private static string WithoutTheTime(string answer) => Instant().Replace(answer, static instant =>
        DateTime.TryParseExact(instant.Value, "MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var told)
            && Math.Abs((DateTime.UtcNow - told).TotalMinutes) < 1 ? "<now>" : instant.Value);

    private static int PlayAgain(List<Case> cases)
    {
        var (next, played, paged, wrong) = (-1, 0, 0, 0);
        var threads = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(() =>
        {
            for (int at; (at = Interlocked.Increment(ref next)) < cases.Count;)
            {
                using var connection = new Simulation().CreateDbConnection();
                connection.Open();
                foreach (var batch in cases[at].Batches)
                {
                    var first = Answer(connection, batch, parameterized: false);
                    // A read refused over what a function's body lacks says so
                    // once more where the plan is made than where one is kept,
                    // as real's does.
                    if (connection.State != System.Data.ConnectionState.Open || AnswersAnew().IsMatch(batch) || first.Contains("Invalid object name", StringComparison.Ordinal))
                        continue;
                    for (var run = 0; run < 5; run++)
                    {
                        // A call with a parameter is compared with the first
                        // such one, @@NESTLEVEL being higher there.
                        var parameterized = run >= 2;
                        if (run == 2)
                            first = Answer(connection, batch, parameterized);
                        _ = Interlocked.Increment(ref played);
                        var again = Answer(connection, batch, parameterized);
                        if (again == first || WithoutTheTime(again) == WithoutTheTime(first))
                            continue;
                        _ = Interlocked.Increment(ref wrong);
                        lock (cases)
                            Console.WriteLine($"{cases[at].Name}{(parameterized ? ", with a parameter" : "")}: ANSWERS OTHERWISE AGAIN\n    {batch.ReplaceLineEndings("\n    ")}\n  first: {Shown(first)}\n  again: {Shown(again)}");
                        break;
                    }
                    foreach (var (constant, parameter) in Pages(batch))
                    {
                        _ = Interlocked.Increment(ref paged);
                        var (written, given) = (RowsOf(connection, constant), RowsOf(connection, parameter));
                        if (written == given)
                            continue;
                        _ = Interlocked.Increment(ref wrong);
                        lock (cases)
                            Console.WriteLine($"{cases[at].Name}: A PAGE'S LENGTH DEPENDS ON HOW IT IS GIVEN\n    {parameter.ReplaceLineEndings("\n    ")}\n  constant:  {written}\n  parameter: {given}");
                    }
                }
            }
        }, 32 << 20)).ToList();
        threads.ForEach(static thread => thread.Start());
        threads.ForEach(static thread => thread.Join());
        Console.WriteLine($"{played} reads played again and {paged} cut to a page, {wrong} answered otherwise");
        return wrong == 0 ? 0 : 1;

        static string Shown(string answer) => answer.Length <= 300 ? answer : $"{answer[..300]}…";
    }

    [GeneratedRegex(@"^\s*select(\s+(distinct|all))?\b", RegexOptions.IgnoreCase)]
    private static partial Regex SelectVerb();

    [GeneratedRegex(@"\border\s+by\b[^()]*$", RegexOptions.IgnoreCase)]
    private static partial Regex EndsOrdered();

    /// <summary>What can't take a page, or has one.</summary>
    [GeneratedRegex(@";|@|\b(top|offset|for\s+(xml|json|browse)|option|union|intersect|except)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TakesNoPage();

    /// <summary><paramref name="batch"/>'s query cut to its first two rows, and where it is ordered to the two after its first, each by constants and by parameters.</summary>
    private static IEnumerable<(string Constant, string Parameter)> Pages(string batch)
    {
        if (TakesNoPage().IsMatch(batch) || !SelectVerb().IsMatch(batch))
            yield break;
        yield return (SelectVerb().Replace(batch, static verb => $"{verb.Value} top (2)"), SelectVerb().Replace(batch, static verb => $"{verb.Value} top (@take)"));
        if (EndsOrdered().IsMatch(batch))
            yield return ($"{batch} offset 1 rows fetch next 2 rows only", $"{batch} offset @skip rows fetch next @take rows only");
    }

    /// <summary>How many rows <paramref name="query"/> gives, or that it is refused.</summary>
    private static string RowsOf(DbConnection connection, string query)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = query;
            command.CommandTimeout = 20;
            foreach (var (name, value) in new[] { ("@take", 2), ("@skip", 1) })
            {
                var parameter = command.CreateParameter();
                (parameter.ParameterName, parameter.Value) = (name, value);
                _ = command.Parameters.Add(parameter);
            }
            using var reader = command.ExecuteReader();
            var rows = 0;
            while (reader.Read())
                rows++;
            return $"{rows} rows";
        }
        catch (Exception refused) when (refused is DbException or NotSupportedException)
        {
            return "refused";
        }
    }

    private static string Answer(DbConnection connection, string batch, bool parameterized)
    {
        var said = new StringBuilder();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 20;
            if (parameterized)
            {
                var parameter = command.CreateParameter();
                (parameter.ParameterName, parameter.Value) = ("@zz_unused", 1);
                _ = command.Parameters.Add(parameter);
            }
            using var reader = command.ExecuteReader();
            do
            {
                while (reader.Read())
                {
                    _ = said.Append('(');
                    for (var i = 0; i < reader.FieldCount; i++)
                        _ = said.Append(i == 0 ? "" : ",").Append(reader.GetValue(i) is var value && value is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(value, CultureInfo.InvariantCulture));
                    _ = said.Append(") ");
                }
                _ = said.Append("; ");
            } while (reader.NextResult());
        }
        catch (DbException refused)
        {
            _ = said.Append('!').Append(GeneratedName().Replace(refused.Message, "__"));
        }
        catch (Exception client) when (client is InvalidOperationException or InvalidCastException or OverflowException or NotSupportedException)
        {
            _ = said.Append("client ").Append(client.GetType().Name);
        }
        return said.ToString();
    }
}
