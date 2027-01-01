// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Limits;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs claim, completion, failure, termination, purge and recovery against each other on shared limit keys and tenants,
/// through the store and the real routines, to show that the one lock order of the step limits holds and that the changes
/// made meanwhile do not wait for the traffic to pause.
/// </summary>
/// <remarks>
/// <para>
/// Four things are asserted. The server's deadlock counter of the database does not move, which also counts a deadlock
/// that a caller would repeat without reporting it. No committed state the sampler reads holds more admitted steps under
/// a limit key or a tenant than the highest bound the run ever gives it. Once the churn stops, every step leaves the
/// queue. No change of a limit, a cap or the settings, and no deletion of a hub, takes anywhere near as long as the
/// churn, which nothing pauses for them.
/// </para>
/// <para>
/// The run has a database of its own, so that the counter counts this run alone. Which calls overlap is up to the
/// scheduler, so a pass says that no deadlock occurred in the calls that ran, which the report counts.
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
public sealed partial class PostgreSqlLimitDeadlockTests(PostgreSqlContainerFixture fixture)
{
	private const string APPLICATION_NAME = "limit-deadlock";
	private const string WORKFLOW_NAME = "LimitWorkflow";
	private const string VERSION = "1.0";
	private const string TERMINATE_PAYLOAD = "terminate";
	private const string SLOWEST_CHANGE = "slowest change in ms";
	private const string SLOWEST_DELETION = "slowest hub deletion in ms";

	/// <summary>A limit that is never changed.</summary>
	private const string FIXED_LIMIT = "fixed";

	/// <summary>A limit whose cap changes, and which is deleted and defined again.</summary>
	private const string CHANGING_LIMIT = "changing";

	/// <summary>A limit with a rate, so that claims refill it.</summary>
	private const string RATED_LIMIT = "rated";

	private const int FIXED_MAX = 2;
	private const int CHANGING_MAX = 3;
	private const int RATED_MAX = 3;

	/// <summary>The tenant whose cap is never changed.</summary>
	private const string FIXED_TENANT = "t0";

	/// <summary>The tenant whose cap changes.</summary>
	private const string CHANGING_TENANT = "t1";

	private const int FIXED_TENANT_CAP = 2;
	private const int CHANGING_TENANT_CAP = 3;
	private const int DEFAULT_CAP = 4;

	private const int INSTANCE_IDS = 40;
	private const int BACKLOG_BOUND = 150;
	private const int MAX_POOL_SIZE = 40;
	private const int CHURN_SECONDS = 20;
	private const int DRAIN_SECONDS = 60;
	private const int HARD_TIMEOUT_SECONDS = 180;

	/// <summary>
	/// A change waits only for the calls that hold the hub when it arrives, which end within milliseconds. A change that
	/// later calls could pass would last about as long as the churn.
	/// </summary>
	private const int SLOWEST_CHANGE_MS = 5000;

	private static readonly string[] _limitKeys = ["k0", "k1"];
	private static readonly string[] _tenants = ["", FIXED_TENANT, CHANGING_TENANT, "t2", "t3"];

	private readonly ConcurrentDictionary<string, int> _tally = new(StringComparer.Ordinal);
	private readonly ConcurrentQueue<string> _failures = new();
	private readonly ConcurrentDictionary<string, int> _peaks = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, string> _violations = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, int> _backlogs = new(StringComparer.Ordinal);

	private volatile bool _isDraining;
	private volatile bool _isFinished;

	private NpgsqlDataSource _dataSource = null!;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimCompleteFailTerminateAndRecovery_RunTogether_RaiseNoDeadlockAndKeepEveryLimit()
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
			string leftOver;
			NpgsqlDataSource dataSource = BuildDataSource(database);
			await using (dataSource.ConfigureAwait(true))
			{
				_dataSource = dataSource;
				(remaining, leftOver) = await RunAsync(observer, timeout.Token).ConfigureAwait(true);
			}

			long deadlocks = await ReadDeadlocksAsync(database, testToken).ConfigureAwait(true);
			string report = Report(deadlocks, remaining, leftOver);
			TestContext.Current.TestOutputHelper?.WriteLine(report);
			TestReport.Write(report);

			Assert.True(deadlocks == 0, report);
			Assert.True(_failures.IsEmpty, report);
			Assert.True(_violations.IsEmpty, report);
			Assert.True(remaining == 0, report);
			AssertEveryRoleRan(report);
			Assert.InRange(_tally.GetValueOrDefault(SLOWEST_CHANGE), 0, SLOWEST_CHANGE_MS);
			Assert.InRange(_tally.GetValueOrDefault(SLOWEST_DELETION), 0, SLOWEST_CHANGE_MS);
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
			MaxPoolSize = MAX_POOL_SIZE,
		};

		return new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
	}

	/// <summary>Runs the churn and then the drain.</summary>
	/// <param name="observer">A data source that takes no part, for the sampler.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of steps left and what they are.</returns>
	private async Task<(long Remaining, string LeftOver)> RunAsync(NpgsqlDataSource observer, CancellationToken cancellationToken)
	{
		List<Hub> hubs = [];
		PostgreSqlWorkflowStore recycled = NewStore("recycled", TimeSpan.FromSeconds(30));
		try
		{
			foreach (string name in (string[])["first", "second"])
			{
				Hub hub = new(name, NewStore(name, TimeSpan.FromSeconds(30)), NewStore(name, TimeSpan.FromMilliseconds(150)));
				hubs.Add(hub);
				await PrepareHubAsync(hub, cancellationToken).ConfigureAwait(false);
			}

			Task sampler = SampleAsync(observer, hubs, cancellationToken);
			List<Task> workers = [];
			List<Task> churn = [RecycleHubAsync(recycled, cancellationToken)];
			foreach (Hub hub in hubs)
			{
				workers.Add(TurnAsync(hub, cancellationToken));
				workers.Add(TurnAsync(hub, cancellationToken));
				workers.Add(ClaimStepsAsync(hub, hub.Store, canExpire: false, cancellationToken));
				workers.Add(ClaimStepsAsync(hub, hub.Store, canExpire: false, cancellationToken));
				workers.Add(ClaimStepsAsync(hub, hub.Store, canExpire: false, cancellationToken));
				workers.Add(ClaimStepsAsync(hub, hub.ShortLeases, canExpire: true, cancellationToken));
				workers.Add(ClaimStepsAsync(hub, hub.ShortLeases, canExpire: true, cancellationToken));
				workers.Add(AdmitAsync(hub, cancellationToken));
				churn.Add(CreateAsync(hub, cancellationToken));
				churn.Add(TerminateAsync(hub, cancellationToken));
				churn.Add(ChangeLimitsAsync(hub, cancellationToken));
			}

			await Task.Delay(TimeSpan.FromSeconds(CHURN_SECONDS), cancellationToken).ConfigureAwait(false);
			_isDraining = true;
			await Task.WhenAll(churn).ConfigureAwait(false);

			(long remaining, string leftOver) = await DrainAsync(observer, hubs, cancellationToken).ConfigureAwait(false);

			_isFinished = true;
			await Task.WhenAll(workers).ConfigureAwait(false);
			await sampler.ConfigureAwait(false);

			return (remaining, leftOver);
		}
		finally
		{
			_isDraining = true;
			_isFinished = true;
			foreach (Hub hub in hubs)
			{
				await hub.Store.DisposeAsync().ConfigureAwait(false);
				await hub.ShortLeases.DisposeAsync().ConfigureAwait(false);
			}

			await recycled.DisposeAsync().ConfigureAwait(false);
		}
	}

	private PostgreSqlWorkflowStore NewStore(string hubName, TimeSpan leaseDuration)
		=> new(
			_dataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = hubName, EnableListenNotify = false, LeaseDuration = leaseDuration }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);

	private static async Task PrepareHubAsync(Hub hub, CancellationToken cancellationToken)
	{
		await hub.Store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await hub.Store.StartAsync(cancellationToken).ConfigureAwait(false);
		await hub.ShortLeases.StartAsync(cancellationToken).ConfigureAwait(false);

		IWorkflowLimitStore limits = hub.Store;
		_ = await limits.SetLimitAsync(new WorkflowLimitDefinition { Name = FIXED_LIMIT, MaxConcurrent = FIXED_MAX }, cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetLimitAsync(Changing(CHANGING_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetLimitAsync(Rated(permits: 100), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessSettingsAsync(Settings(isEnabled: true), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = FIXED_TENANT, MaxRunning = FIXED_TENANT_CAP }, cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = CHANGING_TENANT, MaxRunning = CHANGING_TENANT_CAP }, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	private static WorkflowLimitDefinition Changing(int maxConcurrent) => new() { Name = CHANGING_LIMIT, MaxConcurrent = maxConcurrent };

	private static WorkflowLimitDefinition Rated(int permits)
		=> new() { Name = RATED_LIMIT, MaxConcurrent = RATED_MAX, RatePermits = permits, RatePeriod = TimeSpan.FromSeconds(1), Burst = 5 };

	private static WorkflowFairnessSettings Settings(bool isEnabled) => new() { Enabled = isEnabled, DefaultMaxRunning = DEFAULT_CAP };

	/// <summary>
	/// Reads the admitted steps of every limit key and tenant while the roles run. Each read is one statement, so it sees
	/// one committed state.
	/// </summary>
	private async Task SampleAsync(NpgsqlDataSource observer, IReadOnlyList<Hub> hubs, CancellationToken cancellationToken)
	{
		const string sql = """
			SELECT hub, 'limit', limit_name, limit_key, count(*) FILTER (WHERE visible_at < 'infinity'), count(*)
			FROM workflow.step_messages WHERE hub = ANY(@hubs) AND limit_name IS NOT NULL
			GROUP BY hub, limit_name, limit_key
			UNION ALL
			SELECT hub, 'tenant', fairness_key, '', count(*) FILTER (WHERE visible_at < 'infinity'), count(*)
			FROM workflow.step_messages WHERE hub = ANY(@hubs)
			GROUP BY hub, fairness_key
			""";

		string[] names = [.. hubs.Select(static hub => hub.Name)];
		while (!_isFinished)
		{
			Dictionary<string, int> backlogs = names.ToDictionary(static name => name, static _ => 0, StringComparer.Ordinal);
			NpgsqlCommand command = observer.CreateCommand(sql);
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("hubs", names);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						Observe(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), (int)reader.GetInt64(4));
						if (string.Equals(reader.GetString(1), "tenant", StringComparison.Ordinal))
						{
							backlogs[reader.GetString(0)] += (int)reader.GetInt64(5);
						}
					}
				}
			}

			foreach ((string name, int backlog) in backlogs)
			{
				_backlogs[name] = backlog;
			}

			Count("samples");
			await Task.Delay(2, cancellationToken).ConfigureAwait(false);
		}
	}

	private void Observe(string hub, string kind, string name, string key, int admitted)
	{
		int bound = (kind, name) switch
		{
			("limit", FIXED_LIMIT) => FIXED_MAX,
			("limit", CHANGING_LIMIT) => CHANGING_MAX,
			("limit", RATED_LIMIT) => RATED_MAX,
			("tenant", "") => int.MaxValue,
			("tenant", FIXED_TENANT) => FIXED_TENANT_CAP,
			("tenant", CHANGING_TENANT) => CHANGING_TENANT_CAP,
			_ => DEFAULT_CAP,
		};

		string scope = $"{hub} {kind} {name} {key}".TrimEnd();
		_ = _peaks.AddOrUpdate(scope, admitted, (_, peak) => Math.Max(peak, admitted));
		if (admitted > bound)
		{
			_violations[scope] = $"{scope}: {admitted} admitted, bound {bound}";
		}
	}

	/// <summary>Restores every limit and waits until no step is left.</summary>
	private static async Task<(long Remaining, string LeftOver)> DrainAsync(NpgsqlDataSource observer, IReadOnlyList<Hub> hubs, CancellationToken cancellationToken)
	{
		foreach (Hub hub in hubs)
		{
			IWorkflowLimitStore limits = hub.Store;
			_ = await limits.SetLimitAsync(Changing(CHANGING_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.SetLimitAsync(Rated(permits: 200), cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		const string count = "SELECT count(*) FROM workflow.step_messages";
		long deadline = Environment.TickCount64 + (DRAIN_SECONDS * 1000);
		long remaining;
		do
		{
			await Task.Delay(100, cancellationToken).ConfigureAwait(false);
			remaining = (long)(await SqlStatements.ReadValueAsync(observer, count, cancellationToken).ConfigureAwait(false))!;
		}
		while (remaining > 0 && Environment.TickCount64 < deadline);

		string[] leftOver = await SqlStatements.ReadStringsAsync(
			observer,
			"""
			SELECT concat_ws(' ', s.hub, s.limit_name, s.limit_key, s.fairness_key, s.visible_at, s.lock_token, k.wake_at)
			FROM workflow.step_messages AS s
			LEFT JOIN workflow.limit_keys AS k ON k.hub = s.hub AND k.limit_name = s.limit_name AND k.limit_key = s.limit_key
			LIMIT 20
			""",
			cancellationToken).ConfigureAwait(false);

		return (remaining, string.Join(Environment.NewLine, leftOver));
	}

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

	private string Report(long deadlocks, long remaining, string leftOver)
		=> string.Join(
			Environment.NewLine,
			[
				$"deadlocks {deadlocks}, steps left {remaining}, failures {_failures.Count}, bounds broken {_violations.Count}",
				.. _tally.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"  {pair.Key}: {pair.Value}"),
				"peaks of admitted steps:",
				.. _peaks.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"  {pair.Key}: {pair.Value}"),
				.. _violations.Values,
				.. _failures.Take(10),
				leftOver,
			]);

	/// <summary>A run in which a role did nothing, or no bound was ever reached, would pass without testing anything.</summary>
	private void AssertEveryRoleRan(string report)
	{
		string[] roles =
		[
			"step completed", "step failed", "step abandoned", "step abandoned with delay", "step left to expire",
			"step renewed", "step claimed again", "instance created or replaced", "turn checkpointed", "purged by id",
			"purged by range", "purged by partition", "purged headless", "limit changed", "limit deleted and defined",
			"cap changed", "settings changed", "unused keys removed", "hub deleted",
		];
		Assert.True(roles.All(role => _tally.GetValueOrDefault(role) > 0), report);
		Assert.True(_peaks.Any(static pair => pair.Key.Contains(FIXED_LIMIT, StringComparison.Ordinal) && pair.Value == FIXED_MAX), report);
		Assert.True(_peaks.Any(static pair => pair.Key.EndsWith(FIXED_TENANT, StringComparison.Ordinal) && pair.Value == FIXED_TENANT_CAP), report);
	}

	private void Count(string what, int times = 1) => _ = _tally.AddOrUpdate(what, times, (_, count) => count + times);

	private void Slowest(string what, Stopwatch clock)
	{
		int elapsed = (int)clock.ElapsedMilliseconds;
		_ = _tally.AddOrUpdate(what, elapsed, (_, slowest) => Math.Max(slowest, elapsed));
	}

	private sealed record Hub(string Name, PostgreSqlWorkflowStore Store, PostgreSqlWorkflowStore ShortLeases);
}
