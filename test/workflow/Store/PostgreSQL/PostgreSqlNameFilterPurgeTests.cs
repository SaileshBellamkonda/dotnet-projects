// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The purge under a name restriction: an instance goes only when it has at least one execution and every execution of it is
/// allowed by <see cref="WorkflowNamePatterns.IsExecutionAllowed"/> (the expectation is computed in C# from the seeded rows),
/// so an instance of mixed names survives; a restricted limit is spent on instances that may go; the counts the call returns
/// are the instances it removed; and every row of an instance that stays is still there.
/// </summary>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlNameFilterPurgeTests : IAsyncLifetime
{
	private static readonly string[] _filters = ["Orders/*", "Billing/*", "Orders/*,Billing/*", "Orders/Ship", "**", "Nothing", "*", "Workflow/EntityCall,Orders/*", "counter", "counter,ledger"];

	private static readonly WorkflowStatus[] _finished = [WorkflowStatus.Completed, WorkflowStatus.ContinuedAsNew, WorkflowStatus.Failed, WorkflowStatus.Canceled, WorkflowStatus.Terminated];

	private readonly PostgreSqlContainerFixture _fixture;

	private readonly string _hub = $"name-filter-purge-{Guid.NewGuid():N}";

	private readonly PostgreSqlWorkflowStore _store;

	private readonly DateTime _from = DateTime.UtcNow.AddDays(-1);

	private readonly DateTime _base = DateTime.UtcNow.AddHours(-1);

	private List<Seed> _seeds = [];

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlNameFilterPurgeTests"/> class with a store of its own hub.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
	public PostgreSqlNameFilterPurgeTests(PostgreSqlContainerFixture fixture)
	{
		ArgumentNullException.ThrowIfNull(fixture);

		_fixture = fixture;
		_store = new PostgreSqlWorkflowStore(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = _hub, EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
	}

	/// <summary>Gets the pattern lists the tests run under, as a comma-joined text.</summary>
	/// <value>One row per list.</value>
	public static TheoryData<string> Filters => [.. _filters];

	private IWorkflowStateStore States => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		await ExecuteAsync("CALL workflow.sp_ensure_partitions()", seed: false, TestContext.Current.CancellationToken).ConfigureAwait(false);
		_seeds = BuildSeeds();
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			SELECT @hub, u.instance_id, u.execution_id, u.created_at, u.status
			FROM unnest(@instances, @currentIds, @instanceCreatedAts, @statuses) AS u(instance_id, execution_id, created_at, status);
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT @hub, u.instance_id, u.execution_id, u.created_at, u.name, u.status
			FROM unnest(@execInstances, @execIds, @execCreatedAts, @execNames, @execStatuses) AS u(instance_id, execution_id, created_at, name, status)
			""",
			seed: true,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _store.DisposeAsync().ConfigureAwait(false);

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedPurge_RemovesOnlyInstancesWhoseEveryExecutionIsAllowed_AndReturnsThatCount(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');

		WorkflowPurgeResult result = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = _from, RuntimeStatus = _finished, AllowedNamePatterns = patterns },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		string[] expected = Expected(patterns);
		Assert.Equal(expected.Length, result.DeletedInstanceCount);

		string[] remaining = await RemainingAsync("instances").ConfigureAwait(true);
		Assert.Equal(Sorted(_seeds.Select(static seed => seed.InstanceId).Except(expected, StringComparer.Ordinal)), remaining);

		// Everything an instance that stays owns is still there: its executions, all of them.
		long keptExecutions = _seeds.Where(seed => !expected.Contains(seed.InstanceId, StringComparer.Ordinal)).Sum(static seed => (long)seed.Names.Length);
		Assert.Equal(keptExecutions, await ScalarAsync("SELECT count(*) FROM workflow.executions WHERE hub = @hub").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMixedNameInstance_SurvivesARestrictedPurge_UnlessEveryNameIsAllowed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowPurgeFilter Filter(string[] patterns) => new() { CreatedTimeFrom = _from, RuntimeStatus = _finished, AllowedNamePatterns = patterns, InstanceIds = ["p-mixed-1"] };

		Assert.Equal(0, (await States.PurgeInstancesAsync(Filter(["Orders/*"]), ct).ConfigureAwait(true)).DeletedInstanceCount);
		Assert.Equal(0, (await States.PurgeInstancesAsync(Filter(["Billing/*"]), ct).ConfigureAwait(true)).DeletedInstanceCount);
		Assert.Contains("p-mixed-1", await RemainingAsync("instances").ConfigureAwait(true));
		Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM workflow.executions WHERE hub = @hub AND instance_id = 'p-mixed-1'").ConfigureAwait(true));

		Assert.Equal(1, (await States.PurgeInstancesAsync(Filter(["Orders/*", "Billing/*"]), ct).ConfigureAwait(true)).DeletedInstanceCount);
		Assert.DoesNotContain("p-mixed-1", await RemainingAsync("instances").ConfigureAwait(true));
		Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM workflow.executions WHERE hub = @hub AND instance_id = 'p-mixed-1'").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedLimit_IsSpentOnInstancesThatMayGo_AndTheNextCallsFinishTheRest()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] patterns = ["Orders/*"];
		string[] allowed = Expected(patterns);
		Assert.True(allowed.Length > 4, "The seed must need more than one call of three.");

		// The billing instances are older than every orders instance, so a limit spent before the filter would waste its three on them.
		List<string> deleted = [];
		for (int call = 0; call < 5; call++)
		{
			string[] before = await RemainingAsync("instances").ConfigureAwait(true);
			WorkflowPurgeResult result = await States.PurgeInstancesAsync(
				new WorkflowPurgeFilter { CreatedTimeFrom = _from, RuntimeStatus = _finished, Limit = 3, AllowedNamePatterns = patterns },
				ct).ConfigureAwait(true);
			string[] after = await RemainingAsync("instances").ConfigureAwait(true);

			string[] gone = [.. before.Except(after, StringComparer.Ordinal)];
			Assert.Equal(result.DeletedInstanceCount, gone.Length);
			Assert.True(result.DeletedInstanceCount <= 3);
			Assert.All(gone, id => Assert.Contains(id, allowed));
			deleted.AddRange(gone);
			if (call == 0)
			{
				Assert.Equal(3, result.DeletedInstanceCount);
			}
		}

		Assert.Equal(allowed, Sorted(deleted));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NamedInstances_AreRemovedOnlyWhenAllowed_AndAnUnrestrictedPurgeStillRemovesEveryFinishedOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] named = ["p-orders-1", "p-billing-1", "p-mixed-2", "p-running-1", "@counter@p1", "@ledger@p1", "p-call-1"];

		WorkflowPurgeResult restricted = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = _from, RuntimeStatus = _finished, InstanceIds = named, AllowedNamePatterns = ["Orders/*", "counter"] },
			ct).ConfigureAwait(true);

		string[] expected = Sorted(Expected(["Orders/*", "counter"]).Intersect(named, StringComparer.Ordinal));
		Assert.Equal(expected.Length, restricted.DeletedInstanceCount);
		Assert.Equal(["@counter@p1", "p-orders-1"], expected);

		WorkflowPurgeResult rest = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = _from, RuntimeStatus = _finished },
			ct).ConfigureAwait(true);
		Assert.Equal(Expected(["*"]).Length - expected.Length, rest.DeletedInstanceCount);

		// Only an instance that is not finished stays.
		Assert.Equal(["p-running-1"], await RemainingAsync("instances").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyPatternArrays_ForTheRoutineItself_RemoveNothing_AndThePreviousArgumentListStillBinds()
	{
		foreach (string patterns in new[] { "NULL", "ARRAY[]::TEXT[]", "ARRAY[NULL]::TEXT[]" })
		{
			Assert.Equal(0L, await ScalarAsync($"CALL workflow.sp_purge_instances(@hub, @from, NULL, NULL, NULL, NULL, NULL, 0, {patterns})").ConfigureAwait(true));
		}

		Assert.Equal((long)_seeds.Count, await ScalarAsync("SELECT count(*) FROM workflow.instances WHERE hub = @hub").ConfigureAwait(true));

		long previous = await ScalarAsync("CALL workflow.sp_purge_instances(@hub, @from, NULL, NULL, NULL, NULL, NULL, 0)").ConfigureAwait(true);
		Assert.Equal((long)Expected(["*"]).Length, previous);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRoutine_HasOneSignature_ThatEndsWithTheDefaultedPatterns()
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand("SELECT pg_get_function_arguments(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = 'sp_purge_instances'");
		await using (command.ConfigureAwait(true))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
				// A procedure with an INOUT parameter lists every other one as IN.
				Assert.EndsWith(" p_name_patterns text[] DEFAULT ARRAY['*'::text]", reader.GetString(0), StringComparison.Ordinal);
				Assert.False(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			}
		}
	}

	private static string[] Sorted(IEnumerable<string> ids) => [.. ids.Order(StringComparer.Ordinal)];

	private List<Seed> BuildSeeds()
	{
		List<Seed> seeds = [];
		int tick = 0;
		DateTime Next() => _base.AddSeconds(tick += 2);
		WorkflowStatus Status(int g) => _finished[g % _finished.Length];

		for (int g = 1; g <= 4; g++)
		{
			seeds.Add(new Seed($"p-billing-{g}", ["Billing/Run"], Status(g), Next()));
		}

		for (int g = 1; g <= 7; g++)
		{
			seeds.Add(new Seed($"p-orders-{g}", ["Orders/Ship"], Status(g), Next()));
		}

		// One instance, two runs: never removed by a list that allows only one of the names.
		seeds.Add(new Seed("p-mixed-1", ["Orders/Ship", "Billing/Run"], WorkflowStatus.Completed, Next()));
		seeds.Add(new Seed("p-mixed-2", ["Billing/Run", "Orders/Ship"], WorkflowStatus.Failed, Next()));

		// Never allowed by a restricted list.
		seeds.Add(new Seed("p-call-1", ["Workflow/EntityCall"], WorkflowStatus.Completed, Next()));

		// An entity needs both its entity name and its execution name allowed.
		seeds.Add(new Seed("@counter@p1", ["counter"], WorkflowStatus.Completed, Next()));
		seeds.Add(new Seed("@ledger@p1", ["counter"], WorkflowStatus.Completed, Next()));

		// Finished instances that nothing may remove under a restriction because there is no name to read, and one that is not finished.
		seeds.Add(new Seed("p-headless-1", [], WorkflowStatus.Completed, Next()));
		seeds.Add(new Seed("p-running-1", ["Orders/Ship"], WorkflowStatus.Running, Next()));
		return seeds;
	}

	/// <summary>The finished instances the patterns let go, in ordinal order, as the routine is meant to select them.</summary>
	private string[] Expected(string[] patterns)
	{
		bool unrestricted = WorkflowNamePatterns.IsUnrestricted(patterns);
		return Sorted(_seeds
			.Where(seed => seed.Status != WorkflowStatus.Running
				&& (unrestricted || (seed.Names.Length > 0 && seed.Names.All(name => WorkflowNamePatterns.IsExecutionAllowed(patterns, name, seed.InstanceId)))))
			.Select(static seed => seed.InstanceId));
	}

	private async Task<string[]> RemainingAsync(string table)
	{
		List<string> ids = [];
		NpgsqlCommand command = _fixture.DataSource.CreateCommand($"SELECT DISTINCT instance_id FROM workflow.{table} WHERE hub = @hub");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					ids.Add(reader.GetString(0));
				}
			}
		}

		return Sorted(ids);
	}

	private async Task<long> ScalarAsync(string sql)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("from", _from);
			object? value = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(value, CultureInfo.InvariantCulture);
		}
	}

	private async Task ExecuteAsync(string sql, bool seed, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			if (seed)
			{
				List<(string InstanceId, string ExecutionId, DateTime CreatedAt, string Name, string Status)> executions = [];
				foreach (Seed instance in _seeds)
				{
					for (int run = 0; run < instance.Names.Length; run++)
					{
						executions.Add((instance.InstanceId, $"e{run + 1}", instance.CreatedAt.AddMilliseconds(run * 500), instance.Names[run], run == instance.Names.Length - 1 ? instance.Status.ToString() : "ContinuedAsNew"));
					}
				}

				_ = command.Parameters.AddWithValue("hub", _hub);
				_ = command.Parameters.AddWithValue("instances", _seeds.Select(static seed => seed.InstanceId).ToArray());
				_ = command.Parameters.AddWithValue("currentIds", _seeds.Select(static seed => $"e{Math.Max(seed.Names.Length, 1)}").ToArray());
				_ = command.Parameters.AddWithValue("instanceCreatedAts", _seeds.Select(static seed => seed.CreatedAt.AddMilliseconds(Math.Max(seed.Names.Length - 1, 0) * 500)).ToArray());
				_ = command.Parameters.AddWithValue("statuses", _seeds.Select(static seed => seed.Status.ToString()).ToArray());
				_ = command.Parameters.AddWithValue("execInstances", executions.Select(static e => e.InstanceId).ToArray());
				_ = command.Parameters.AddWithValue("execIds", executions.Select(static e => e.ExecutionId).ToArray());
				_ = command.Parameters.AddWithValue("execCreatedAts", executions.Select(static e => e.CreatedAt).ToArray());
				_ = command.Parameters.AddWithValue("execNames", executions.Select(static e => e.Name).ToArray());
				_ = command.Parameters.AddWithValue("execStatuses", executions.Select(static e => e.Status).ToArray());
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>One seeded instance: its id, the names of its executions in order, the status of the last one and when it began.</summary>
	private sealed record Seed(string InstanceId, string[] Names, WorkflowStatus Status, DateTime CreatedAt);
}
