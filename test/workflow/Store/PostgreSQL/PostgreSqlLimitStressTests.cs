// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Limits;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs many claimers of one hub with weighted order against writers, late lease renewals and changes of weights, caps,
/// limits and the order itself, so that the claimers meet on the clock rows.
/// </summary>
/// <remarks>
/// <para>
/// Every queued step has to be completed exactly once and none may be left. The server's deadlock counter of the database
/// does not move, no claim is seen waiting for a lock (a table that autovacuum holds for a moment aside), no clock goes
/// back, no committed state holds more admitted steps under a limit or a cap than the highest bound of the run, no step is
/// claimed while another claimer holds its lease, and a renewed lease is not taken away.
/// </para>
/// <para>
/// Which calls overlap is up to the scheduler, so a pass speaks for the calls that ran, which the report counts. The run
/// has a database of its own, so that the counter and the sessions are those of this run alone.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The SQL text is fixed in this class; no value comes from a user.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness",
	Justification = "Chooses which call a test role makes next.")]
public sealed partial class PostgreSqlLimitStressTests(PostgreSqlContainerFixture fixture)
{
	private const string HUB = "stress";
	private const string APPLICATION_NAME = "limit-stress";

	private const string SHARED_LIMIT = "shared";
	private const string RATED_LIMIT = "rated";
	private const int SHARED_MAX = 6;
	private const int RATED_MAX = 4;

	private const string CAPPED_KEY = "t0";
	private const int CAPPED_KEY_MAX = 3;
	private const int DEFAULT_CAP_MAX = 8;

	private const int PRODUCERS = 3;
	private const int CLAIMERS = 14;
	private const int LATE_CLAIMERS = 4;
	private const int BACKLOG_BOUND = 300;
	private const int CHURN_SECONDS = 20;
	private const int DRAIN_SECONDS = 90;
	private const int HARD_TIMEOUT_SECONDS = 240;
	private const int SLOWEST_CHANGE_MS = 5000;

	private static readonly string[] _keys = ["", CAPPED_KEY, "t1", "t2", "t3"];

	private readonly ConcurrentDictionary<string, int> _tally = new(StringComparer.Ordinal);
	private readonly ConcurrentQueue<string> _failures = new();
	private readonly ConcurrentDictionary<string, int> _peaks = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, string> _violations = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<Guid, bool> _queued = new();
	private readonly ConcurrentDictionary<Guid, int> _completed = new();

	// The steps a claimer holds a lease on that no other claim may reach.
	private readonly ConcurrentDictionary<Guid, bool> _held = new();

	private volatile bool _isDraining;
	private volatile bool _isFinished;
	private volatile int _backlog;

	private NpgsqlDataSource _dataSource = null!;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ParallelClaimersAndChanges_InWeightedOrder_ServeEveryStepOnce()
	{
		CancellationToken testToken = TestContext.Current.CancellationToken;
		PostgreSqlOwnDatabase own = new(fixture);
		await using (own.ConfigureAwait(true))
		{
			NpgsqlDataSource observer = await own.GetDataSourceAsync(testToken).ConfigureAwait(true);
			string database = (string)(await SqlStatements.ReadValueAsync(observer, "SELECT current_database()::TEXT", testToken).ConfigureAwait(true))!;

			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(testToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(HARD_TIMEOUT_SECONDS));

			long remaining;
			NpgsqlDataSource dataSource = BuildDataSource(database);
			await using (dataSource.ConfigureAwait(true))
			{
				_dataSource = dataSource;
				remaining = await RunAsync(observer, timeout.Token).ConfigureAwait(true);
			}

			long deadlocks = await ReadDeadlocksAsync(database, testToken).ConfigureAwait(true);
			int unserved = _queued.Keys.Count(id => !_completed.ContainsKey(id));
			string report = Report(deadlocks, remaining, unserved);
			TestContext.Current.TestOutputHelper?.WriteLine(report);
			TestReport.Write(report);

			Assert.True(deadlocks == 0, report);
			Assert.True(_failures.IsEmpty, report);
			Assert.True(_violations.IsEmpty, report);
			Assert.True(remaining == 0 && unserved == 0, report);
			Assert.All(_completed.Values, times => Assert.True(times == 1, report));
			AssertEveryRoleRan(report);
			Assert.InRange(_tally.GetValueOrDefault("slowest change in ms"), 0, SLOWEST_CHANGE_MS);
		}
	}

	private NpgsqlDataSource BuildDataSource(string database)
	{
		NpgsqlConnectionStringBuilder builder = new(fixture.ConnectionString)
		{
			Database = database,
			ApplicationName = APPLICATION_NAME,
			// A deadlock is found in milliseconds instead of a second.
			Options = "-c deadlock_timeout=50ms",
			IncludeErrorDetail = true,
			MaxPoolSize = 40,
		};

		return new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
	}

	/// <summary>Runs the churn and then the drain.</summary>
	/// <param name="observer">A data source that takes no part, for the sampler.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of steps left in the queue.</returns>
	private async Task<long> RunAsync(NpgsqlDataSource observer, CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = NewStore(TimeSpan.FromSeconds(60));
		PostgreSqlWorkflowStore shortLeases = NewStore(TimeSpan.FromMilliseconds(100));
		try
		{
			string[] instances = await PrepareHubAsync(store, shortLeases, cancellationToken).ConfigureAwait(false);

			Task sampler = SampleAsync(observer, cancellationToken);
			List<Task> claimers = [BackstopAsync(store, cancellationToken)];
			for (int index = 0; index < CLAIMERS; index++)
			{
				claimers.Add(ClaimStepsAsync(store, cancellationToken));
			}

			for (int index = 0; index < LATE_CLAIMERS; index++)
			{
				claimers.Add(RenewLateAsync(shortLeases, store, cancellationToken));
			}

			List<Task> churn = [ChangeAsync(store, cancellationToken)];
			for (int index = 0; index < PRODUCERS; index++)
			{
				churn.Add(QueueAsync(instances[index], cancellationToken));
			}

			await Task.Delay(TimeSpan.FromSeconds(CHURN_SECONDS), cancellationToken).ConfigureAwait(false);
			_isDraining = true;
			await Task.WhenAll(churn).ConfigureAwait(false);

			long remaining = await DrainAsync(observer, store, cancellationToken).ConfigureAwait(false);

			_isFinished = true;
			await Task.WhenAll(claimers).ConfigureAwait(false);
			await sampler.ConfigureAwait(false);

			return remaining;
		}
		finally
		{
			_isDraining = true;
			_isFinished = true;
			await store.DisposeAsync().ConfigureAwait(false);
			await shortLeases.DisposeAsync().ConfigureAwait(false);
		}
	}

	private PostgreSqlWorkflowStore NewStore(TimeSpan leaseDuration)
		=> new(
			_dataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = HUB, EnableListenNotify = false, LeaseDuration = leaseDuration }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);

	/// <summary>Defines the limits, the order and the keys, and creates the instances the steps report to.</summary>
	private static async Task<string[]> PrepareHubAsync(
		PostgreSqlWorkflowStore store,
		PostgreSqlWorkflowStore shortLeases,
		CancellationToken cancellationToken)
	{
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await store.StartAsync(cancellationToken).ConfigureAwait(false);
		await shortLeases.StartAsync(cancellationToken).ConfigureAwait(false);

		IWorkflowLimitStore limits = store;
		_ = await limits.SetLimitAsync(Shared(SHARED_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetLimitAsync(Rated(permits: 400), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessSettingsAsync(Settings(isEnabled: true, DEFAULT_CAP_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = CAPPED_KEY, MaxRunning = CAPPED_KEY_MAX }, cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "t1", Weight = 4 }, cancellationToken: cancellationToken).ConfigureAwait(false);

		IWorkflowStore engine = store;
		string[] instances = [.. Enumerable.Range(0, PRODUCERS).Select(static index => "producer-" + index.ToString(CultureInfo.InvariantCulture))];
		foreach (string instance in instances)
		{
			await engine.CreateWorkflowAsync(
				new CreateWorkflowRequest
				{
					InstanceId = instance,
					ExecutionId = Guid.NewGuid().ToString("N"),
					ExecutionCreatedAt = DateTime.UtcNow,
					Name = "StressWorkflow",
					Version = "1.0",
					StartMessagePayload = "start",
					DedupeStatuses = [],
				},
				cancellationToken).ConfigureAwait(false);
		}

		return instances;
	}

	private static WorkflowLimitDefinition Shared(int maxConcurrent) => new() { Name = SHARED_LIMIT, MaxConcurrent = maxConcurrent };

	private static WorkflowLimitDefinition Rated(int permits)
		=> new() { Name = RATED_LIMIT, MaxConcurrent = RATED_MAX, RatePermits = permits, RatePeriod = TimeSpan.FromSeconds(1), Burst = 5 };

	private static WorkflowFairnessSettings Settings(bool isEnabled, int defaultCap) => new() { Enabled = isEnabled, DefaultMaxRunning = defaultCap };

	private void Count(string what, int times = 1) => _ = _tally.AddOrUpdate(what, times, (_, count) => count + times);

	/// <summary>A run in which a role did nothing, or no bound was ever reached, would pass without testing anything.</summary>
	private void AssertEveryRoleRan(string report)
	{
		string[] roles =
		[
			"step queued", "step completed", "step abandoned", "step abandoned with delay", "step left to expire",
			"lease renewed late", "weight changed", "cap changed", "limit changed", "order switched", "samples", "clock moved",
		];
		Assert.True(roles.All(role => _tally.GetValueOrDefault(role) > 0), report);
		Assert.True(_peaks.GetValueOrDefault("limit " + SHARED_LIMIT) > 1, report);
		Assert.True(_peaks.GetValueOrDefault("key " + CAPPED_KEY) == CAPPED_KEY_MAX, report);
	}

	private string Report(long deadlocks, long remaining, int unserved)
		=> string.Join(
			Environment.NewLine,
			[
				$"deadlocks {deadlocks}, steps left {remaining}, queued {_queued.Count}, not completed {unserved}, failures {_failures.Count}, violations {_violations.Count}",
				.. _tally.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"  {pair.Key}: {pair.Value}"),
				"peaks of admitted steps:",
				.. _peaks.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"  {pair.Key}: {pair.Value}"),
				.. _violations.Values.Take(10),
				.. _failures.Take(10),
			]);

	/// <summary>Reads the deadlock counter once every backend of the run has exited, which is when each reports its own.</summary>
	private async Task<long> ReadDeadlocksAsync(string database, CancellationToken cancellationToken)
	{
		NpgsqlDataSource server = fixture.DataSource;
		string sessions = $"SELECT count(*) FROM pg_stat_activity WHERE datname = '{database}' AND application_name = '{APPLICATION_NAME}'";
		long deadline = Environment.TickCount64 + 30_000;
		while ((long)(await SqlStatements.ReadValueAsync(server, sessions, cancellationToken).ConfigureAwait(false))! > 0)
		{
			Assert.True(Environment.TickCount64 < deadline, "The sessions of the run did not end.");
			await Task.Delay(50, cancellationToken).ConfigureAwait(false);
		}

		return (long)(await SqlStatements.ReadValueAsync(server, $"SELECT deadlocks FROM pg_stat_database WHERE datname = '{database}'", cancellationToken).ConfigureAwait(false))!;
	}
}
