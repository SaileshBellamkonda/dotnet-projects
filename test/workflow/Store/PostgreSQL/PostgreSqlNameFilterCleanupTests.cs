// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The entity cleanup under a name restriction: the report holds only entities that
/// <see cref="WorkflowNamePatterns.IsExecutionAllowed"/> allows (the expectation is computed in C# from the seeded rows), the
/// deletion removes exactly what the report lists and nothing else, an entity that is not allowed keeps every row it has, and
/// a restricted page or limit is spent on allowed entities only. An entity is allowed only when every execution of its
/// instance is, an earlier one included, because removing it removes them all.
/// </summary>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlNameFilterCleanupTests : IAsyncLifetime
{
	private static readonly string[] _filters = ["counter", "ledger", "counter,ledger", "**", "Nothing", "*", "Workflow/EntityCall,counter", "c?unter"];

	private readonly PostgreSqlContainerFixture _fixture;

	private readonly string _hub = $"name-filter-cleanup-{Guid.NewGuid():N}";

	private readonly PostgreSqlWorkflowStore _store;

	private List<Seed> _seeds = [];

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlNameFilterCleanupTests"/> class with a store of its own hub.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
	public PostgreSqlNameFilterCleanupTests(PostgreSqlContainerFixture fixture)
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

	private IWorkflowEntityStore Entities => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		await ExecuteAsync("CALL workflow.sp_ensure_partitions()", seed: false, TestContext.Current.CancellationToken).ConfigureAwait(false);
		_seeds = BuildSeeds();
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			SELECT @hub, u.instance_id, 'e1', CURRENT_TIMESTAMP, 'Running'
			FROM unnest(@instances) AS u(instance_id);
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT @hub, i.instance_id, 'e1', i.current_execution_created_at, u.name, 'Running', u.status
			FROM unnest(@instances, @names, @statuses) AS u(instance_id, name, status)
			JOIN workflow.instances AS i ON i.hub = @hub AND i.instance_id = u.instance_id;
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT @hub, i.instance_id, 'e0', i.current_execution_created_at - INTERVAL '1 second', u.earlier, 'ContinuedAsNew'
			FROM unnest(@instances, @earlier) AS u(instance_id, earlier)
			JOIN workflow.instances AS i ON i.hub = @hub AND i.instance_id = u.instance_id
			WHERE u.earlier IS NOT NULL
			""",
			seed: true,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _store.DisposeAsync().ConfigureAwait(false);

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheReport_UnderARestriction_HoldsOnlyAllowedEntities(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');

		EntityCleanupResult report = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = true, RemoveEmptyEntities = true, AllowedNamePatterns = patterns },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(Expected(patterns, SeedKind.Locked), Sorted(report.InstanceIdsWithOrphanedLocks));
		Assert.Equal(Expected(patterns, SeedKind.Empty), Sorted(report.EmptyEntityInstanceIds));
	}

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDeletion_UnderARestriction_RemovesExactlyWhatTheReportLists_AndLeavesEveryOtherRow(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');
		CancellationToken ct = TestContext.Current.CancellationToken;

		EntityCleanupResult report = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true, AllowedNamePatterns = patterns },
			ct).ConfigureAwait(true);

		// Every seeded id is named, the disallowed and the never-empty ones included: the pattern list alone decides.
		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [.. _seeds.Select(static seed => seed.InstanceId)], AllowedNamePatterns = patterns },
			ct).ConfigureAwait(true);

		string[] deleted = Sorted(applied.DeletedInstanceIds);
		Assert.Equal(Sorted(report.EmptyEntityInstanceIds), deleted);
		Assert.Equal(Expected(patterns, SeedKind.Empty), deleted);

		string[] remaining = await RemainingAsync().ConfigureAwait(true);
		Assert.Equal(Sorted(_seeds.Select(static seed => seed.InstanceId).Except(deleted, StringComparer.Ordinal)), remaining);
		Assert.Equal(remaining, await RemainingAsync("executions").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnrestrictedDeletion_RemovesEveryEmptyEntityItNames_OneWayOrTheOther()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] empty = Expected(["*"], SeedKind.Empty);

		EntityCleanupApplyResult first = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [.. _seeds.Select(static seed => seed.InstanceId)], AllowedNamePatterns = ["*"] },
			ct).ConfigureAwait(true);

		Assert.Equal(empty, Sorted(first.DeletedInstanceIds));
		Assert.Equal(_seeds.Count - empty.Length, (await RemainingAsync().ConfigureAwait(true)).Length);

		// A second batch, through the request that carries no restriction at all, over rows of its own.
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			VALUES (@hub, '@counter@again', 'e1', CURRENT_TIMESTAMP, 'Running');
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT hub, instance_id, 'e1', current_execution_created_at, 'Workflow/EntityCall', 'Running', '{"entityExists":false}'
			FROM workflow.instances WHERE hub = @hub AND instance_id = '@counter@again'
			""",
			seed: false,
			ct,
			withHub: true).ConfigureAwait(true);

		EntityCleanupApplyResult second = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = ["@counter@again"] },
			ct).ConfigureAwait(true);

		Assert.Equal(["@counter@again"], second.DeletedInstanceIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedLimit_AndPage_AreSpentOnAllowedEntitiesOnly()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] all = [.. _seeds.Select(static seed => seed.InstanceId)];

		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = all, Limit = 2, AllowedNamePatterns = ["ledger"] },
			ct).ConfigureAwait(true);

		Assert.Equal(2, applied.DeletedInstanceIds.Count);
		Assert.All(applied.DeletedInstanceIds, id => Assert.Contains(id, Expected(["ledger"], SeedKind.Empty)));

		long page = await ScalarAsync("SELECT count(*) FROM workflow.fn_list_entities_for_cleanup(@hub, TRUE, TRUE, NULL, 2, NULL, ARRAY['counter'])").ConfigureAwait(true);
		Assert.Equal(2L, page);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyPatternArrays_ForTheRoutinesThemselves_SelectNothing_AndThePreviousArgumentListsStillBind()
	{
		foreach (string patterns in new[] { "NULL", "ARRAY[]::TEXT[]", "ARRAY[NULL]::TEXT[]" })
		{
			Assert.Equal(0L, await ScalarAsync($"SELECT count(*) FROM workflow.fn_list_entities_for_cleanup(p_hub => @hub, p_release_orphaned_locks => TRUE, p_remove_empty_entities => TRUE, p_name_patterns => {patterns})").ConfigureAwait(true));
			Assert.Empty(await CallAsync($"CALL workflow.sp_apply_entity_cleanup(@hub, NULL, NULL, NULL, @ids, {patterns})").ConfigureAwait(true));
		}

		Assert.Equal((long)_seeds.Count, await ScalarAsync("SELECT count(*) FROM workflow.instances WHERE hub = @hub").ConfigureAwait(true));

		long previous = await ScalarAsync("SELECT count(*) FROM workflow.fn_list_entities_for_cleanup(@hub, TRUE, TRUE, NULL, 1000, NULL)").ConfigureAwait(true);
		Assert.Equal((long)_seeds.Count(static seed => seed.Kind != SeedKind.Live), previous);

		string[] deleted = await CallAsync("CALL workflow.sp_apply_entity_cleanup(@hub, NULL, NULL, NULL, @ids)").ConfigureAwait(true);
		Assert.Equal(Expected(["*"], SeedKind.Empty), Sorted(deleted));
	}

	[Theory]
	[InlineData("fn_list_entities_for_cleanup")]
	[InlineData("sp_apply_entity_cleanup")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRoutine_HasOneSignature_ThatEndsWithTheDefaultedPatterns(string routine)
	{
		ArgumentNullException.ThrowIfNull(routine);

		NpgsqlCommand command = _fixture.DataSource.CreateCommand("SELECT pg_get_function_arguments(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = @routine");
		await using (command.ConfigureAwait(true))
		{
			_ = command.Parameters.AddWithValue("routine", routine);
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

	private static List<Seed> BuildSeeds()
	{
		List<Seed> seeds = [];

		for (int g = 1; g <= 4; g++)
		{
			seeds.Add(new Seed($"@counter@e{g}", "counter", SeedKind.Empty));
			seeds.Add(new Seed($"@ledger@e{g}", "ledger", SeedKind.Empty));
		}

		// The entity is "counter" but its execution is named "ledger": allowed only when both names are.
		seeds.Add(new Seed("@counter@m1", "ledger", SeedKind.Empty));
		seeds.Add(new Seed("@counter@m2", "ledger", SeedKind.Locked));

		// Never allowed by a restricted list, whatever the entity name.
		seeds.Add(new Seed("@counter@call1", "Workflow/EntityCall", SeedKind.Empty));

		seeds.Add(new Seed("@counter@l1", "counter", SeedKind.Locked));
		seeds.Add(new Seed("@counter@l2", "counter", SeedKind.Locked));
		seeds.Add(new Seed("@ledger@l1", "ledger", SeedKind.Locked));

		// Judged by every execution: the current one is allowed by a list that refuses an earlier one. "a1" sorts first, so a
		// restricted limit would be spent on it if the earlier execution were not judged before the limit.
		seeds.Add(new Seed("@ledger@a1", "ledger", SeedKind.Empty, EarlierName: "counter"));
		seeds.Add(new Seed("@counter@r1", "counter", SeedKind.Empty, EarlierName: "ledger"));
		seeds.Add(new Seed("@counter@r2", "counter", SeedKind.Locked, EarlierName: "Workflow/EntityCall"));

		// A live entity is a candidate for nothing.
		seeds.Add(new Seed("@counter@live1", "counter", SeedKind.Live));
		seeds.Add(new Seed("@ledger@live1", "ledger", SeedKind.Live));
		return seeds;
	}

	private static string StatusOf(Seed seed)
		=> seed.Kind switch
		{
			SeedKind.Empty => """{"entityExists":false}""",
			SeedKind.Locked => """{"entityExists":false,"lockedBy":"owner"}""",
			_ => """{"entityExists":true}""",
		};

	private static string[] Sorted(IEnumerable<string> ids) => [.. ids.Order(StringComparer.Ordinal)];

	/// <summary>The instance ids of a kind that the patterns allow, in ordinal order, as the routines are meant to select them.</summary>
	private string[] Expected(string[] patterns, SeedKind kind)
		=> Sorted(_seeds
			.Where(seed => seed.Kind == kind
				&& WorkflowNamePatterns.IsExecutionAllowed(patterns, seed.Name, seed.InstanceId)
				&& (seed.EarlierName is null || WorkflowNamePatterns.IsExecutionAllowed(patterns, seed.EarlierName, seed.InstanceId)))
			.Select(static seed => seed.InstanceId));

	private async Task<string[]> RemainingAsync(string table = "instances")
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

	private async Task<string[]> CallAsync(string sql)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("ids", _seeds.Select(static seed => seed.InstanceId).ToArray());
			object? result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			return result is string[] ids ? ids : [];
		}
	}

	private async Task<long> ScalarAsync(string sql)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
		}
	}

	private async Task ExecuteAsync(string sql, bool seed, CancellationToken cancellationToken, bool withHub = false)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			if (seed)
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
				_ = command.Parameters.AddWithValue("instances", _seeds.Select(static seed => seed.InstanceId).ToArray());
				_ = command.Parameters.AddWithValue("names", _seeds.Select(static seed => seed.Name).ToArray());
				_ = command.Parameters.AddWithValue("statuses", _seeds.Select(StatusOf).ToArray());
				_ = command.Parameters.AddWithValue("earlier", _seeds.Select(static seed => seed.EarlierName).ToArray());
			}
			else if (withHub)
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>The kind of entity a seed is: one the empty predicate reports, one holding a lock, or a live one.</summary>
	private enum SeedKind
	{
		Empty,
		Locked,
		Live,
	}

	/// <summary>
	/// One seeded entity: its instance id, the name of its current execution, its kind and, when it ran before, the name of
	/// the earlier execution.
	/// </summary>
	private sealed record Seed(string InstanceId, string Name, SeedKind Kind, string? EarlierName = null);
}
