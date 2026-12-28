using System.Diagnostics.Tracing;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The ids SqlClient names its connections and requests by, as an event
/// session reports them: its <c>ClientConnectionId</c>, and the activity a
/// request came from (captured 2026-12-28 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class CausalityWireTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Listens to SqlClient's traces, which makes it send its activity with every request.</summary>
    private sealed class Listening : EventListener
    {
        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft.Data.SqlClient.EventSource")
                this.EnableEvents(eventSource, EventLevel.Informational, EventKeywords.All);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EventsCarryTheClientsIds(bool listening)
    {
        var token = this.TestContext.CancellationToken;
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        Wire.ExecInProc(simulation, $"""
            create event session s on server
            add event sqlserver.sql_statement_starting (action (sqlserver.client_connection_id) where sqlserver.client_connection_id = '{connection.ClientConnectionId}'),
            add event sqlserver.rpc_starting (action (sqlserver.client_connection_id) where sqlserver.client_connection_id = '{connection.ClientConnectionId}')
            add target package0.ring_buffer with (track_causality = on)
            """);
        Wire.ExecInProc(simulation, "alter event session s on server state = start");
        using (listening ? new Listening() : null)
        {
            await using var batch = new SqlCommand("select 1; select 2", connection);
            _ = await batch.ExecuteNonQueryAsync(token);
            await using var call = new SqlCommand("sp_who", connection) { CommandType = System.Data.CommandType.StoredProcedure };
            _ = await call.ExecuteNonQueryAsync(token);
        }
        await using var other = await Wire.OpenAsync(listener, token);
        await using var read = new SqlCommand("select target_data from sys.dm_xe_session_targets t join sys.dm_xe_sessions s on s.address = t.event_session_address where s.name = 's'", other);
        var events = System.Xml.Linq.XDocument.Parse((string)(await read.ExecuteScalarAsync(token))!).Root!.Elements("event").Select(static @event =>
            (Name: (string)@event.Attribute("name")!, Actions: @event.Elements("action").ToDictionary(static action => (string)action.Attribute("name")!, static action => (string)action.Element("value")!))).ToArray();
        AreEqual("sql_statement_starting 1,sql_statement_starting 2,rpc_starting 1", string.Join(',', events.Select(static @event => $"{@event.Name} {@event.Actions["attach_activity_id"][37..]}")));
        IsTrue(events.All(@event => @event.Actions["client_connection_id"] == connection.ClientConnectionId.ToString().ToUpperInvariant()));
        AreEqual("True,False,True", string.Join(',', events.Select(static @event => @event.Actions.ContainsKey("attach_activity_id_xfer"))));
        IsTrue(Guid.TryParse(events[0].Actions["attach_activity_id_xfer"][..36], out var activity) && activity != Guid.Empty);
    }
}
