// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// A running worker with the compliance steps and workflows for the two domains of <see cref="ComplianceStepHost"/>,
/// over PostgreSQL. Each host has a hub of its own, so what it reads from the database is what it wrote.
/// </summary>
internal sealed class ComplianceWorkflowHost : IAsyncDisposable
{
	private static readonly TimeSpan _deadline = TimeSpan.FromMinutes(2);

	private readonly string _hub = "compliance-" + Guid.NewGuid().ToString("N");

	private readonly DirectoryInfo _archives = Directory.CreateTempSubdirectory("nt-compliance-");

	private readonly NpgsqlDataSource _database;

	private IHost? _worker;

	private ComplianceWorkflowHost(NpgsqlDataSource database) => _database = database;

	/// <summary>Gets the devices that the default domain reaches.</summary>
	internal ScriptedFleet DefaultFleet { get; } = new(TimeProvider.System);

	/// <summary>Gets the devices that the branch domain reaches.</summary>
	internal ScriptedFleet BranchFleet { get; } = new(TimeProvider.System);

	private IHost Worker => _worker ?? throw new InvalidOperationException("The host has not been started.");

	/// <summary>Starts a worker over the inventory sources.</summary>
	internal static async Task<ComplianceWorkflowHost> StartAsync(NpgsqlDataSource database, IEnumerable<ListInventorySource> sources, CancellationToken cancellationToken)
	{
		ComplianceWorkflowHost host = new(database);
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		_ = builder.Logging.ClearProviders();
		_ = builder.Services.AddSingleton(database);
		_ = builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = host._hub);
		INetTillerBuilder defaultDomain = ComplianceStepHost.AddDomains(
			builder.Services, host.DefaultFleet, host.BranchFleet, host._archives, SampleConfiguration.PACK_JSON);
		foreach (ListInventorySource source in sources)
		{
			_ = defaultDomain.ConfigureState(state => state.AddInventorySource(source));
		}

		_ = builder.Services.AddWorkflowWorker(static worker => worker
			.AddNetTillerManagementComplianceSteps()
			.AddNetTillerManagementComplianceSteps(ComplianceStepHost.BRANCH));
		_ = builder.Services.AddWorkflowClient();

		host._worker = builder.Build();
		await host._worker.StartAsync(cancellationToken).ConfigureAwait(false);
		return host;
	}

	/// <summary>Gets the sink of a domain.</summary>
	internal RecordingComplianceSink Sink(string? domain = null) =>
		Assert.Single(Worker.Services.GetKeyedServices<IComplianceScanSink>(domain).OfType<RecordingComplianceSink>());

	/// <summary>Runs a workflow to its end and gives its result.</summary>
	internal async Task<(string InstanceId, TResult Result)> RunAsync<TResult>(string workflow, object input, CancellationToken cancellationToken)
	{
		IWorkflowClient client = Worker.Services.GetRequiredService<IWorkflowClient>();
		string instanceId = Guid.NewGuid().ToString("N");
		_ = await client.StartWorkflowAsync(instanceId, workflow, "V1", input, cancellationToken).ConfigureAwait(false);
		WorkflowSnapshot? finished = await client.WaitForCompletionAsync(instanceId, null, _deadline, cancellationToken).ConfigureAwait(false);

		Assert.NotNull(finished);
		Assert.True(finished.Status == WorkflowStatus.Completed, $"The workflow ended as {finished.Status}: {finished.FailureDetails?.ErrorMessage}");
		return (instanceId, Assert.IsType<TResult>(JsonPayloadSerializer.Default.Deserialize(finished.Output!, typeof(TResult))));
	}

	/// <summary>Gets every row that the hub has in a table of the workflow schema, each as JSON with all its columns.</summary>
	internal Task<List<string>> RowsAsync(string table, CancellationToken cancellationToken) =>
		ReadAsync($"SELECT row_to_json(t)::text FROM workflow.{table} AS t WHERE t.hub = @hub", static reader => reader.GetString(0), cancellationToken);

	/// <summary>Gets the recorded history of every execution of the hub, in order.</summary>
	internal async Task<IReadOnlyList<IReadOnlyList<WorkflowEvent>>> HistoriesAsync(CancellationToken cancellationToken)
	{
		List<(string Execution, string Payload)> rows = await ReadAsync(
			"SELECT instance_id || '/' || execution_id, payload FROM workflow.history WHERE hub = @hub ORDER BY instance_id, execution_id, sequence_number",
			static reader => (reader.GetString(0), reader.GetString(1)),
			cancellationToken).ConfigureAwait(false);

		// The wire format of the history; the options of the engine itself are internal to it.
		JsonSerializerOptions wire = new()
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			PropertyNameCaseInsensitive = true,
			Converters = { new WorkflowEventJsonConverter(), new UtcDateTimeConverter(), new JsonStringEnumConverter() },
		};
		return
		[
			.. rows.GroupBy(static row => row.Execution, static row => row.Payload)
				.Select(execution => execution.Select(payload => JsonSerializer.Deserialize<WorkflowEvent>(payload, wire)!).ToList()),
		];
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_worker is not null)
		{
			await _worker.StopAsync(CancellationToken.None).ConfigureAwait(false);
			_worker.Dispose();
		}

		ComplianceStepHost.DeleteArchives(_archives);
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is one of the two queries above with a table name the tests write.")]
	private async Task<List<T>> ReadAsync<T>(string query, Func<NpgsqlDataReader, T> read, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = _database.CreateCommand(query);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<T> rows = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(read(reader));
				}

				return rows;
			}
		}
	}
}
