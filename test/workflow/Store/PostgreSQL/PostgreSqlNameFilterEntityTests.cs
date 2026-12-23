// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The entity page and the entity total under a name restriction: an entity is listed and counted only when both the entity
/// name of its instance id and the name of its execution are allowed (the expectation is computed in C# from the seeded rows
/// with <see cref="WorkflowNamePatterns.IsExecutionAllowed"/>), a restricted page is filled from allowed rows only, the total
/// equals the sum of the pages, and the row-access audit records exactly the rows a call returned.
/// </summary>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlNameFilterEntityTests : IAsyncLifetime
{
	private static readonly string[] _filters = ["Orders/*", "Orders/*,ship", "counter", "ledger", "counter,ledger", "**", "Nothing", "*", "Workflow/EntityCall,counter", "c?unter"];

	private readonly PostgreSqlContainerFixture _fixture;

	private readonly string _hub = $"name-filter-entities-{Guid.NewGuid():N}";

	private readonly PostgreSqlWorkflowStore _store;

	private List<Seed> _seeds = [];

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlNameFilterEntityTests"/> class with a store of its own hub.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
	public PostgreSqlNameFilterEntityTests(PostgreSqlContainerFixture fixture)
	{
		ArgumentNullException.ThrowIfNull(fixture);

		_fixture = fixture;
		_store = new PostgreSqlWorkflowStore(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = _hub, EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
	}

	/// <summary>Gets the pattern lists the paging tests run under, as a comma-joined text.</summary>
	/// <value>One row per list.</value>
	public static TheoryData<string> Filters => [.. _filters];

	private IWorkflowEntityStore Entities => _store;

	private IWorkflowInsightsStore Insights => _store;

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
			JOIN workflow.instances AS i ON i.hub = @hub AND i.instance_id = u.instance_id
			""",
			seed: true,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _store.DisposeAsync().ConfigureAwait(false);

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThePages_UnderARestriction_HoldExactlyTheAllowedEntities_AndTheTotalAgrees(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');

		string[] listed = await ListAsync(patterns, pageSize: 4, prefix: null, lockedOnly: null).ConfigureAwait(true);
		long total = await Insights.CountEntitiesAsync(new WorkflowEntityQuery { AllowedNamePatterns = patterns }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		string[] expected = Expected(patterns, prefix: null, lockedOnly: null);
		Assert.Equal(expected, Sorted(listed));
		Assert.Equal(listed.Length, listed.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal((long)expected.Length, total);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedPage_IsFilledFromAllowedRows_AndCombinesWithThePrefixAndLockFilters()
	{
		string[] ledger = ["ledger"];

		WorkflowEntityQueryResult first = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { AllowedNamePatterns = ledger, PageSize = 4 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(4, first.Entities.Count);
		Assert.NotNull(first.ContinuationToken);

		string[] byPrefix = await ListAsync(["counter", "ledger"], pageSize: 3, prefix: "@counter@", lockedOnly: null).ConfigureAwait(true);
		string[] locked = await ListAsync(["counter", "ledger"], pageSize: 3, prefix: null, lockedOnly: true).ConfigureAwait(true);
		string[] unlocked = await ListAsync(["counter", "ledger"], pageSize: 3, prefix: null, lockedOnly: false).ConfigureAwait(true);

		Assert.Equal(Expected(["counter", "ledger"], "@counter@", null), Sorted(byPrefix));
		Assert.Equal(Expected(["counter", "ledger"], null, true), Sorted(locked));
		Assert.Equal(Expected(["counter", "ledger"], null, false), Sorted(unlocked));
		Assert.NotEmpty(locked);
		Assert.NotEmpty(byPrefix);

		long lockedTotal = await Insights.CountEntitiesAsync(
			new WorkflowEntityQuery { AllowedNamePatterns = ["counter", "ledger"], LockedOnly = true },
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal((long)locked.Length, lockedTotal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnrestrictedCaller_SeesEveryExistingEntity_OneWayOrTheOther_AndAnEmptyListSelectsNothing()
	{
		string[] none = await ListAsync(null, pageSize: 5, prefix: null, lockedOnly: null).ConfigureAwait(true);
		string[] star = await ListAsync(["*"], pageSize: 5, prefix: null, lockedOnly: null).ConfigureAwait(true);
		string[] everyExisting = [.. _seeds.Where(static seed => seed.Exists).Select(static seed => seed.InstanceId).Order(StringComparer.Ordinal)];

		Assert.Equal(everyExisting, Sorted(none));
		Assert.Equal(none, star);
		Assert.Empty(await ListAsync([], pageSize: 5, prefix: null, lockedOnly: null).ConfigureAwait(true));
		Assert.Equal(0L, await Insights.CountEntitiesAsync(new WorkflowEntityQuery { AllowedNamePatterns = [] }, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(everyExisting.Length, await Insights.CountEntitiesAsync(new WorkflowEntityQuery(), TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAuditRecordsExactlyTheEntitiesTheCallReturned_UnderARestriction()
	{
		string[] patterns = ["ledger"];

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { AllowedNamePatterns = patterns, PageSize = 4 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		string[] returned = [.. page.Entities.Select(static entity => entity.InstanceId).Order(StringComparer.Ordinal)];
		string[] audited = await ReadAuditAsync().ConfigureAwait(true);

		Assert.Equal(4, returned.Length);
		Assert.Equal(returned, audited);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyPatternArrays_ForTheRoutinesThemselves_SelectNothing_AndThePreviousArgumentListsStillBind()
	{
		foreach (string patterns in new[] { "NULL", "ARRAY[]::TEXT[]", "ARRAY[NULL]::TEXT[]" })
		{
			Assert.Equal(0L, await ScalarAsync($"SELECT count(*) FROM workflow.fn_query_entities(p_hub => @hub, p_name_patterns => {patterns})").ConfigureAwait(true));
			Assert.Equal(0L, await ScalarAsync($"SELECT entity_count FROM workflow.fn_count_entities(p_hub => @hub, p_name_patterns => {patterns})").ConfigureAwait(true));
		}

		long existing = _seeds.Count(static seed => seed.Exists);
		Assert.Equal(existing, await ScalarAsync("SELECT count(*) FROM workflow.fn_query_entities(@hub, NULL, FALSE, 1000, NULL, NULL)").ConfigureAwait(true));
		Assert.Equal(existing, await ScalarAsync("SELECT entity_count FROM workflow.fn_count_entities(@hub, NULL, NULL)").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("fn_query_entities")]
	[InlineData("fn_count_entities")]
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
				Assert.EndsWith(", p_name_patterns text[] DEFAULT ARRAY['*'::text]", reader.GetString(0), StringComparison.Ordinal);
				Assert.False(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			}
		}
	}

	private static List<Seed> BuildSeeds()
	{
		List<Seed> seeds = [];

		for (int g = 1; g <= 24; g++)
		{
			seeds.Add(new Seed($"@counter@{g:D2}", "counter", Exists: true, Locked: g % 6 == 0));
		}

		for (int g = 1; g <= 10; g++)
		{
			seeds.Add(new Seed($"@ledger@{g:D2}", "ledger", Exists: true, Locked: g % 5 == 0));
		}

		for (int g = 1; g <= 3; g++)
		{
			seeds.Add(new Seed($"@ship@{g}", "Orders/Ship", Exists: true, Locked: false));
		}

		// The entity is "counter" but its execution is named "ledger": allowed only when both names are.
		for (int g = 1; g <= 3; g++)
		{
			seeds.Add(new Seed($"@counter@mixed{g}", "ledger", Exists: true, Locked: false));
		}

		// Never allowed by a restricted list, whatever the entity name.
		seeds.Add(new Seed("@counter@call1", "Workflow/EntityCall", Exists: true, Locked: false));
		seeds.Add(new Seed("@ledger@call1", "Workflow/EntityCall", Exists: true, Locked: true));

		// An entity that does not exist is in no page and no total.
		seeds.Add(new Seed("@counter@gone1", "counter", Exists: false, Locked: false));
		seeds.Add(new Seed("@ledger@gone1", "ledger", Exists: false, Locked: false));
		return seeds;
	}

	private static string[] Sorted(IEnumerable<string> ids) => [.. ids.Order(StringComparer.Ordinal)];

	private static string StatusOf(Seed seed)
		=> seed.Exists
			? seed.Locked ? """{"entityExists":true,"lockedBy":"owner"}""" : """{"entityExists":true}"""
			: """{"entityExists":false}""";

	/// <summary>The instance ids the patterns and the other filters let through, in ordinal order, as the routines are meant to select them.</summary>
	private string[] Expected(string[] patterns, string? prefix, bool? lockedOnly)
		=> [.. _seeds
			.Where(seed => seed.Exists
				&& (prefix is null || seed.InstanceId.StartsWith(prefix, StringComparison.Ordinal))
				&& (lockedOnly is null || seed.Locked == lockedOnly)
				&& WorkflowNamePatterns.IsExecutionAllowed(patterns, seed.Name, seed.InstanceId))
			.Select(static seed => seed.InstanceId)
			.Order(StringComparer.Ordinal)];

	private async Task<string[]> ListAsync(string[]? patterns, int pageSize, string? prefix, bool? lockedOnly)
	{
		List<string> listed = [];
		string? token = null;
		do
		{
			WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { AllowedNamePatterns = patterns, PageSize = pageSize, InstanceIdStartsWith = prefix, LockedOnly = lockedOnly, ContinuationToken = token },
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			listed.AddRange(page.Entities.Select(static entity => entity.InstanceId));
			token = page.ContinuationToken;
		}
		while (token is not null);

		return [.. listed];
	}

	private async Task<string[]> ReadAuditAsync()
	{
		List<string> audited = [];
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(
			"SELECT primary_key_data->>'instance_id' FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND table_name = 'executions' AND primary_key_data->>'hub' = @hub");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					audited.Add(reader.GetString(0));
				}
			}
		}

		return Sorted(audited);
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

	private async Task ExecuteAsync(string sql, bool seed, CancellationToken cancellationToken)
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
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>One seeded entity: its instance id, the name of its first execution, whether it exists and whether it holds a lock.</summary>
	private sealed record Seed(string InstanceId, string Name, bool Exists, bool Locked);
}
