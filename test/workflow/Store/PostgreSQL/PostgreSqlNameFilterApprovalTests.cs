// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The approval query under a name restriction: a restricted caller sees only the approvals of executions that
/// <see cref="WorkflowNamePatterns.IsExecutionAllowed"/> allows (the expectation is computed in C# from the seeded rows),
/// page after page; an approval whose execution row is gone is left out for a restricted caller and kept for an unrestricted
/// one; and the row-access audit records exactly the approvals a call returns.
/// </summary>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlNameFilterApprovalTests : IAsyncLifetime
{
	private static readonly string[] _filters = ["Orders/*", "Orders/Ship", "Billing/*", "counter", "counter,ledger", "Ledger/Sync", "**", "Nothing", "*"];

	private readonly PostgreSqlContainerFixture _fixture;

	private readonly string _hub = $"name-filter-approvals-{Guid.NewGuid():N}";

	private readonly PostgreSqlWorkflowStore _store;

	private readonly DateTime _base = DateTime.UtcNow.AddHours(-1);

	private List<Seed> _seeds = [];

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlNameFilterApprovalTests"/> class with a store of its own hub.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
	public PostgreSqlNameFilterApprovalTests(PostgreSqlContainerFixture fixture)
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

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		await ExecuteAsync("CALL workflow.sp_ensure_partitions()", seed: false, TestContext.Current.CancellationToken).ConfigureAwait(false);
		_seeds = BuildSeeds();
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			SELECT @hub, u.instance_id, 'e1', u.created_at, 'Running'
			FROM unnest(@instances, @createdAts) AS u(instance_id, created_at);
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT @hub, u.instance_id, 'e1', u.created_at, u.name, 'Running'
			FROM unnest(@instances, @createdAts, @names) AS u(instance_id, created_at, name);
			INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at, status, completed_at)
			SELECT @hub, u.approval_id, u.instance_id, 'e1', 1, 'group', 'description', u.requested_at, u.requested_at + INTERVAL '1 day', u.status,
				CASE WHEN u.status = 'Pending' THEN NULL ELSE u.requested_at + INTERVAL '1 minute' END
			FROM unnest(@approvals, @approvalInstances, @requestedAts, @statuses) AS u(approval_id, instance_id, requested_at, status)
			""",
			seed: true,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _store.DisposeAsync().ConfigureAwait(false);

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheQuery_UnderARestriction_ReturnsOnlyApprovalsOfAllowedExecutions_AcrossPages(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');

		string[] listed = await ListAsync(patterns, pageSize: 4, statuses: null).ConfigureAwait(true);

		Assert.Equal(Expected(patterns, statuses: null), listed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedQuery_ThatSpansSeveralPages_ReallyPages_AndKeepsApprovalsOfGoneExecutionsOut_WhileAnUnrestrictedOneKeepsThem()
	{
		string[] restricted = await ListAsync(["**"], pageSize: 3, statuses: null).ConfigureAwait(true);
		string[] star = await ListAsync(["*"], pageSize: 3, statuses: null).ConfigureAwait(true);
		string[] none = await ListAsync(null, pageSize: 3, statuses: null).ConfigureAwait(true);

		Assert.True(restricted.Length > 9, "The seed must need more than three pages of three.");
		Assert.DoesNotContain(restricted, static id => id.StartsWith("a-gone", StringComparison.Ordinal));
		Assert.Equal(_seeds.Count, star.Length);
		Assert.Contains("a-gone-1", star);
		Assert.Equal(star, none);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRestriction_CombinesWithTheStatusFilter_AndEmptyListsSelectNothing()
	{
		string[] patterns = ["Orders/*"];

		string[] pending = await ListAsync(patterns, pageSize: 5, statuses: [WorkflowApprovalStatus.Pending]).ConfigureAwait(true);

		Assert.Equal(Expected(patterns, [WorkflowApprovalStatus.Pending]), pending);
		Assert.NotEmpty(pending);
		Assert.Empty(await ListAsync([], pageSize: 5, statuses: null).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAuditRecordsExactlyTheApprovalsTheCallReturned_UnderARestriction()
	{
		string[] patterns = ["Orders/*"];

		string[] returned = await ListOnePageAsync(patterns, pageSize: 4).ConfigureAwait(true);
		string[] audited = await ReadAuditAsync().ConfigureAwait(true);

		Assert.Equal(4, returned.Length);
		Assert.Equal([.. returned.Order(StringComparer.Ordinal)], audited);
		Assert.All(audited, id => Assert.Contains(id, Expected(patterns, statuses: null)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyPatternArrays_ForTheRoutineItself_SelectNothing_AndThePreviousArgumentListStillBinds()
	{
		foreach (string patterns in new[] { "NULL", "ARRAY[]::TEXT[]", "ARRAY[NULL]::TEXT[]" })
		{
			Assert.Equal(0L, await ScalarAsync($"SELECT count(*) FROM workflow.fn_query_approvals(p_hub => @hub, p_name_patterns => {patterns})").ConfigureAwait(true));
		}

		Assert.Equal((long)_seeds.Count, await ScalarAsync("SELECT count(*) FROM workflow.fn_query_approvals(@hub, NULL, NULL, NULL, 1000, NULL, NULL)").ConfigureAwait(true));
		Assert.Equal((long)_seeds.Count, await ScalarAsync("SELECT count(*) FROM workflow.fn_query_approvals(p_hub => @hub, p_page_size => 1000)").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRoutine_HasOneSignature_ThatEndsWithTheDefaultedPatterns()
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand("SELECT pg_get_function_arguments(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = 'fn_query_approvals'");
		await using (command.ConfigureAwait(true))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
				Assert.EndsWith(", p_name_patterns text[] DEFAULT ARRAY['*'::text]", reader.GetString(0), StringComparison.Ordinal);
				Assert.False(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			}
		}
	}

	private List<Seed> BuildSeeds()
	{
		string[] names = ["Orders/Ship", "Billing/Run", "Orders/Bill", "Ledger/Sync"];
		List<Seed> seeds = [];
		int tick = 0;
		DateTime Next() => _base.AddSeconds(++tick);
		WorkflowApprovalStatus Status(int g) => g % 5 == 0 ? WorkflowApprovalStatus.Approved : WorkflowApprovalStatus.Pending;

		for (int g = 1; g <= 40; g++)
		{
			seeds.Add(new Seed($"a-{g:D2}", $"wf-{g:D2}", names[g % 4], Next(), Status(g), ExecutionExists: true));
		}

		for (int g = 1; g <= 3; g++)
		{
			seeds.Add(new Seed($"a-counter-{g}", $"@counter@{g}", "counter", Next(), Status(g), ExecutionExists: true));
		}

		// The execution carries the name "counter" but the entity is "ledger": allowed only when both names are.
		seeds.Add(new Seed("a-mixed-1", "@ledger@1", "counter", Next(), WorkflowApprovalStatus.Pending, ExecutionExists: true));
		for (int g = 1; g <= 3; g++)
		{
			seeds.Add(new Seed($"a-gone-{g}", $"gone-{g}", "Orders/Ship", Next(), WorkflowApprovalStatus.Pending, ExecutionExists: false));
		}

		return seeds;
	}

	/// <summary>The approval ids the patterns allow and the status filter lets through, oldest request first, as the routine is meant to select them.</summary>
	private string[] Expected(string[]? patterns, WorkflowApprovalStatus[]? statuses)
	{
		bool unrestricted = patterns is null || WorkflowNamePatterns.IsUnrestricted(patterns);
		return [.. _seeds
			.Where(seed => (statuses is null || statuses.Contains(seed.Status)) && (unrestricted || (seed.ExecutionExists && WorkflowNamePatterns.IsExecutionAllowed(patterns!, seed.Name, seed.InstanceId))))
			.OrderBy(static seed => seed.RequestedAt)
			.Select(static seed => seed.ApprovalId)];
	}

	private async Task<string[]> ListAsync(string[]? patterns, int pageSize, WorkflowApprovalStatus[]? statuses)
	{
		List<string> listed = [];
		string? token = null;
		do
		{
			WorkflowApprovalQueryResult page = await ((IWorkflowApprovalStore)_store).QueryApprovalsAsync(
				new WorkflowApprovalQuery { AllowedNamePatterns = patterns, PageSize = pageSize, Statuses = statuses, ContinuationToken = token },
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			listed.AddRange(page.Approvals.Select(static approval => approval.Request.ApprovalId));
			token = page.ContinuationToken;
		}
		while (token is not null);

		return [.. listed];
	}

	private async Task<string[]> ListOnePageAsync(string[] patterns, int pageSize)
	{
		WorkflowApprovalQueryResult page = await ((IWorkflowApprovalStore)_store).QueryApprovalsAsync(
			new WorkflowApprovalQuery { AllowedNamePatterns = patterns, PageSize = pageSize },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		return [.. page.Approvals.Select(static approval => approval.Request.ApprovalId)];
	}

	private async Task<string[]> ReadAuditAsync()
	{
		List<string> audited = [];
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(
			"SELECT primary_key_data->>'approval_id' FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND table_name = 'approvals' AND primary_key_data->>'hub' = @hub ORDER BY 1");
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

		return [.. audited.Order(StringComparer.Ordinal)];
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
				Seed[] withExecution = [.. _seeds.Where(static seed => seed.ExecutionExists).GroupBy(static seed => seed.InstanceId).Select(static group => group.First())];
				_ = command.Parameters.AddWithValue("hub", _hub);
				_ = command.Parameters.AddWithValue("instances", withExecution.Select(static seed => seed.InstanceId).ToArray());
				_ = command.Parameters.AddWithValue("createdAts", withExecution.Select(static seed => seed.RequestedAt).ToArray());
				_ = command.Parameters.AddWithValue("names", withExecution.Select(static seed => seed.Name).ToArray());
				_ = command.Parameters.AddWithValue("approvals", _seeds.Select(static seed => seed.ApprovalId).ToArray());
				_ = command.Parameters.AddWithValue("approvalInstances", _seeds.Select(static seed => seed.InstanceId).ToArray());
				_ = command.Parameters.AddWithValue("requestedAts", _seeds.Select(static seed => seed.RequestedAt).ToArray());
				_ = command.Parameters.AddWithValue("statuses", _seeds.Select(static seed => seed.Status.ToString()).ToArray());
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>One seeded approval of the first execution (<c>e1</c>) of an instance, which has an execution row unless it is gone.</summary>
	private sealed record Seed(string ApprovalId, string InstanceId, string Name, DateTime RequestedAt, WorkflowApprovalStatus Status, bool ExecutionExists);
}
