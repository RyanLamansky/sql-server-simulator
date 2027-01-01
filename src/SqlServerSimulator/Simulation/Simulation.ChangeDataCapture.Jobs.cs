using System.Globalization;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The SQL Server Agent jobs of change data capture: one that reads the log and
// one that clears out old changes, made with a database's first captured table
// and described in msdb.dbo.cdc_jobs. The Agent is stopped here, so neither
// runs, and each says so as real's does over a stopped Agent; what they would
// do, a commit does by itself and sp_cdc_cleanup_change_table does when asked.
partial class Simulation
{
    /// <summary>A job's step that tells where the changes come from, the message real's first step raises.</summary>
    private const string CaptureJobStart = "RAISERROR(22801, 10, -1)";

    private static string CaptureJobName(Database database, string jobType) => $"cdc.{database.Name}_{jobType}";

    private static string CaptureJobType(SqlValue value, string procedure, int line)
    {
        var jobType = TextOf(value);
        return jobType is null ? "(null)"
            : BuiltInToken.Equals(jobType, "capture") ? "capture"
            : BuiltInToken.Equals(jobType, "cleanup") ? "cleanup"
            : throw AtSystemProcedureLine("sys." + procedure, SimulatedSqlException.CdcJobTypeInvalid(jobType), line);
    }

    private static void RequireCaptureJobs(BatchContext batch, string procedure)
    {
        if (batch.CurrentDatabase.ChangeDataCapture is null)
            throw AtSystemProcedureLine("sys.sp_MScdc_job_security_check", SimulatedSqlException.CdcNotEnabledOnDatabase(batch.CurrentDatabase.Name), 20);
        RequireCaptureOwner(batch, procedure, 1);
    }

    private bool HasCaptureJob(BatchContext batch, string jobType, int databaseId) =>
        this.Databases["msdb"].Schemas["dbo"].HeapTables.ContainsKey("cdc_jobs")
            && this.CaptureQueryFinds(batch, string.Create(CultureInfo.InvariantCulture, $"select 1 from msdb.dbo.cdc_jobs where database_id = {databaseId} and job_type = '{jobType}'"));

    /// <summary>
    /// The settings one call gives a job, checked as real does; null is one
    /// left out.
    /// </summary>
    private static void CheckCaptureJobSettings(string jobType, ReadOnlySpan<SqlValue> settings, string procedure, bool adding)
    {
        var (maxtrans, maxscans, continuous, interval) = (settings[0], settings[1], settings[2], settings[3]);
        var (retention, threshold) = (settings[4], settings[5]);
        if (jobType == "capture" && !retention.IsNull)
            throw At(SimulatedSqlException.CdcRetentionOfCaptureJob(), 39);
        if (jobType == "cleanup" && !(maxtrans.IsNull && maxscans.IsNull && continuous.IsNull && interval.IsNull))
            throw At(SimulatedSqlException.CdcCaptureSettingOfCleanupJob(), 49);
        if (!maxtrans.IsNull && maxtrans.AsInt32 <= 0)
            throw At(SimulatedSqlException.CdcMaxtransInvalid(), 55);
        if (!maxscans.IsNull && maxscans.AsInt32 <= 0)
            throw At(SimulatedSqlException.CdcMaxscansInvalid(), 61);
        if (!interval.IsNull && interval.AsInt64 is < 0 or > 86399)
            throw At(SimulatedSqlException.CdcPollingIntervalInvalid(), 68);
        if (!retention.IsNull && retention.AsInt64 is <= 0 or > 52594800)
            throw At(SimulatedSqlException.CdcRetentionInvalid(), 75);
        if (!threshold.IsNull && threshold.AsInt64 <= 0)
            throw At(SimulatedSqlException.CdcThresholdInvalid(), 82);

        SimulatedSqlException At(SimulatedSqlException error, int line) => AtSystemProcedureLine(procedure, error, adding ? line + 102 : line);
    }

    /// <summary><c>sys.sp_cdc_add_job</c>; a job the database has already is left as it is.</summary>
    private IEnumerable<SimulatedStatementOutcome> AddCaptureJob(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        RequireCaptureJobs(batch, "sp_cdc_add_job");
        var jobType = CaptureJobType(values[0], "sp_cdc_add_job", 75);
        CheckCaptureJobSettings(jobType, values.AsSpan(2, 6), "sys.sp_cdc_add_job", adding: true);
        return this.MakeCaptureJob(batch, jobType, starts: values[1].IsNull || values[1].AsBoolean, values[2..8]);
    }

    private IEnumerable<SimulatedStatementOutcome> MakeCaptureJob(BatchContext batch, string jobType, bool starts, SqlValue[] settings)
    {
        if (this.HasCaptureJob(batch, jobType, batch.CurrentDatabase.Id))
            yield break;
        var database = batch.CurrentDatabase;
        var name = QuotedText(CaptureJobName(database, jobType));
        var capture = jobType == "capture";
        if (!this.Databases["msdb"].Schemas["dbo"].HeapTables.ContainsKey("cdc_jobs"))
        {
            this.RunCaptureStatements(batch, """
                create table msdb.dbo.cdc_jobs (database_id int not null, job_type nvarchar(20) not null, job_id uniqueidentifier null, maxtrans int null, maxscans int null, continuous bit null,
                    pollinginterval bigint null, retention bigint null, threshold bigint null, primary key clustered (database_id, job_type))
                """);
            this.Databases["msdb"].Schemas["dbo"].HeapTables["cdc_jobs"].IsMsShipped = true;
        }
        var step = $"@job_name = {name}, @server = @@servername, @database_name = {QuotedText(database.Name)}, @subsystem = N'TSQL', @flags = 4, @retry_interval = 1";
        this.RunCaptureStatements(batch, $"""
            declare @job uniqueidentifier, @today int = convert(int, convert(char(8), getdate(), 112));
            exec msdb.dbo.sp_add_job @job_name = {name}, @enabled = 1, @description = {(capture ? "N'CDC Log Scan Job'" : "N'CDC Cleanup Job'")}, @category_name = {(capture ? "N'REPL-LogReader'" : "N'REPL-Checkup'")}, @owner_login_name = N'sa', @job_id = @job output;
            {(capture ? $"""
            exec msdb.dbo.sp_add_jobstep {step}, @step_name = N'Starting Change Data Capture Collection Agent', @command = N'{CaptureJobStart}', @retry_attempts = 10, @on_success_action = 3, @on_fail_action = 3;
            exec msdb.dbo.sp_add_jobstep {step}, @step_name = N'Change Data Capture Collection Agent', @command = N'sys.sp_MScdc_capture_job', @retry_attempts = 2147483647;
            exec msdb.dbo.sp_add_jobschedule @job_name = {name}, @name = N'CDC capture agent schedule.', @enabled = 1, @freq_type = 64, @active_start_date = @today;
            """ : $"""
            exec msdb.dbo.sp_add_jobstep {step}, @step_name = N'Change Data Capture Cleanup Agent', @command = N'sys.sp_MScdc_cleanup_job', @retry_attempts = 10;
            exec msdb.dbo.sp_add_jobschedule @job_name = {name}, @name = N'CDC cleanup agent schedule.', @enabled = 1, @freq_type = 4, @freq_interval = 1, @freq_subday_type = 1, @freq_subday_interval = 1, @active_start_time = 20000, @active_start_date = @today;
            """)}
            exec msdb.dbo.sp_add_jobserver @job_name = {name}, @server_name = @@servername;
            insert msdb.dbo.cdc_jobs values (db_id(), '{jobType}', @job, {(capture ? $"{Setting(0, "10000")}, {Setting(1, "10")}, {Setting(2, "1")}, {Setting(3, "5")}, 0, 0" : $"0, 0, 0, 0, {Setting(4, "4320")}, {Setting(5, "4999")}")});
            """);
        yield return AgentNotRunningNotice(batch);
        if (starts)
            yield return AgentNotRunningNotice(batch);

        string Setting(int index, string unset) => CaptureJobSetting(settings[index]) ?? unset;
    }

    private static string? CaptureJobSetting(SqlValue value) =>
        value.IsNull ? null : value.Type == SqlType.Bit ? (value.AsBoolean ? "1" : "0") : value.CoerceTo(SqlType.BigInt).AsInt64.ToString(CultureInfo.InvariantCulture);

    /// <summary><c>sys.sp_cdc_change_job</c>: the settings given replace the job's.</summary>
    private IEnumerable<SimulatedStatementOutcome> ChangeCaptureJob(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        const string Internal = "sys.sp_cdc_change_job_internal";
        RequireCaptureJobs(batch, "sp_cdc_change_job");
        var jobType = CaptureJobType(values[0], "sp_cdc_change_job", 39);
        if (!this.HasCaptureJob(batch, jobType, batch.CurrentDatabase.Id))
            throw AtSystemProcedureLine(Internal, SimulatedSqlException.CdcJobMissing(jobType), 33);
        CheckCaptureJobSettings(jobType, values.AsSpan(1, 6), Internal, adding: false);
        string[] columns = ["maxtrans", "maxscans", "continuous", "pollinginterval", "retention", "threshold"];
        var changes = columns.Select((column, i) => (column, Value: CaptureJobSetting(values[1 + i]))).Where(static change => change.Value is not null).Select(static change => $"{change.column} = {change.Value}").ToArray();
        if (changes.Length != 0)
            this.RunCaptureStatements(batch, $"update msdb.dbo.cdc_jobs set {string.Join(", ", changes)} where database_id = db_id() and job_type = '{jobType}'");
        yield break;
    }

    /// <summary><c>sys.sp_cdc_drop_job</c>; nothing, where the database has no such job.</summary>
    private IEnumerable<SimulatedStatementOutcome> DropCaptureJob(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        if (batch.CurrentDatabase.ChangeDataCapture is null)
            return [];
        RequireCaptureJobs(batch, "sp_cdc_drop_job");
        return this.RemoveCaptureJob(batch, CaptureJobType(values[0], "sp_cdc_drop_job", 35), batch.CurrentDatabase.Id);
    }

    private IEnumerable<SimulatedStatementOutcome> RemoveCaptureJob(BatchContext batch, string jobType, int databaseId)
    {
        if (!this.HasCaptureJob(batch, jobType, databaseId))
            yield break;
        this.RunCaptureStatements(batch, string.Create(CultureInfo.InvariantCulture, $"""
            declare @job uniqueidentifier = (select job_id from msdb.dbo.cdc_jobs where database_id = {databaseId} and job_type = '{jobType}');
            if exists (select 1 from msdb.dbo.sysjobs where job_id = @job) exec msdb.dbo.sp_delete_job @job_id = @job;
            delete msdb.dbo.cdc_jobs where database_id = {databaseId} and job_type = '{jobType}';
            """));
        yield return AgentNotRunningNotice(batch);
    }

    /// <summary>Drops a database's jobs as its capture ends or it is dropped, and <c>msdb.dbo.cdc_jobs</c> with the last database's.</summary>
    private IEnumerable<SimulatedStatementOutcome> RemoveCaptureJobs(BatchContext batch, int databaseId)
    {
        foreach (var outcome in this.RemoveCaptureJob(batch, "capture", databaseId).Concat(this.RemoveCaptureJob(batch, "cleanup", databaseId)))
            yield return outcome;
        if (this.Databases["msdb"].Schemas["dbo"].HeapTables.ContainsKey("cdc_jobs") && !this.CaptureQueryFinds(batch, "select 1 from msdb.dbo.cdc_jobs"))
            this.RunCaptureStatements(batch, "drop table msdb.dbo.cdc_jobs");
    }

    /// <summary><c>sys.sp_cdc_start_job</c> and <c>sys.sp_cdc_stop_job</c>: requests the stopped Agent doesn't get.</summary>
    private IEnumerable<SimulatedStatementOutcome> StartCaptureJob(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        this.RequireCaptureJobToNotify(batch, values[0], "sp_cdc_start_job", 43);
        return [AgentNotRunningNotice(batch)];
    }

    /// <inheritdoc cref="StartCaptureJob"/>
    private IEnumerable<SimulatedStatementOutcome> StopCaptureJob(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        this.RequireCaptureJobToNotify(batch, values[0], "sp_cdc_stop_job", 43);
        return [ExtendedProcedureRefusal(batch, SimulatedSqlException.AgentNotRunning())];
    }

    private void RequireCaptureJobToNotify(BatchContext batch, SqlValue value, string procedure, int line)
    {
        RequireCaptureJobs(batch, procedure);
        var jobType = CaptureJobType(value, procedure, line);
        if (!this.HasCaptureJob(batch, jobType, batch.CurrentDatabase.Id))
            throw AtSystemProcedureLine($"sys.{procedure}_internal", SimulatedSqlException.CdcJobMissing(jobType), 29);
    }

    /// <summary><c>sys.sp_cdc_help_jobs</c>.</summary>
    private IEnumerable<SimulatedStatementOutcome> HelpCaptureJobs(BatchContext batch, SqlValue[] values, List<ProcArgument> arguments)
    {
        RequireCaptureJobs(batch, "sp_cdc_help_jobs");
        return this.ExecuteDynamicBatch(batch, this.Databases["msdb"].Schemas["dbo"].HeapTables.ContainsKey("cdc_jobs")
            ? "select c.job_id, c.job_type, j.name as job_name, c.maxtrans, c.maxscans, c.continuous, c.pollinginterval, c.retention, c.threshold from msdb.dbo.cdc_jobs c join msdb.dbo.sysjobs j on j.job_id = c.job_id where c.database_id = db_id() order by c.job_type"
            : "select cast(null as uniqueidentifier) as job_id, cast(null as nvarchar(20)) as job_type, cast(null as sysname) as job_name, 0 as maxtrans, 0 as maxscans, cast(0 as bit) as continuous, cast(0 as bigint) as pollinginterval, cast(0 as bigint) as retention, cast(0 as bigint) as threshold where 1 = 0",
            null, viaSystemProcedure: true, runsIn: batch.CurrentDatabase);
    }
}
