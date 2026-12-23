// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The list, count and trend routines under a name restriction: the executions a restricted caller sees, page by page, are
/// those <see cref="WorkflowNamePatterns.IsExecutionAllowed"/> allows (the expectation is computed in C# from the seeded
/// rows, not read from the database), and the counts and the trend agree with the rows that are listed. A caller that
/// passes no patterns, or the previous argument list, gets today's answers.
/// </summary>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlNameFilterQueryTests : IAsyncLifetime
{
	private static readonly string[] _filtersWithPaging = ["Orders/*", "Orders/Ship", "Billing/*", "Ledger/Sync", "Orders/*,counter", "counter,ledger", "Workflow/*", "*", "**", "Nothing"];

	private readonly PostgreSqlContainerFixture _fixture;

	private readonly string _hub = $"name-filter-{Guid.NewGuid():N}";

	private readonly PostgreSqlWorkflowStore _store;

	private readonly DateTime _base = DateTime.UtcNow;

	private List<Row> _rows = [];

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlNameFilterQueryTests"/> class with a store of its own hub.</summary>
	/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
	public PostgreSqlNameFilterQueryTests(PostgreSqlContainerFixture fixture)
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
	public static TheoryData<string> Filters => [.. _filtersWithPaging];

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		await ExecuteAsync("CALL workflow.sp_ensure_partitions()", null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		_rows = BuildRows();
		await SeedAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _store.DisposeAsync().ConfigureAwait(false);

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AList_UnderARestriction_HoldsOnlyAllowedExecutions_AcrossPages_InBothOrders(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');
		foreach (bool descending in new[] { false, true })
		{
			foreach ((bool includePrevious, bool includeHidden, bool excludeEntities) in new[] { (false, false, false), (true, true, false), (true, false, true) })
			{
				string[] listed = await ListAsync(patterns, descending, includePrevious, includeHidden, excludeEntities, pageSize: 7).ConfigureAwait(true);

				Assert.Equal(Expected(patterns, descending, includePrevious, includeHidden, excludeEntities), listed);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedList_ThatSpansSeveralPages_ReallyPages_AndKeepsEarlierExecutionsOfAnotherNameOut()
	{
		string[] patterns = ["Orders/*"];

		string[] listed = await ListAsync(patterns, descending: false, includePrevious: true, includeHidden: true, excludeEntities: false, pageSize: 5).ConfigureAwait(true);

		Assert.True(listed.Length > 15, "The seed must need more than three pages of five.");
		Assert.DoesNotContain("swap-1/e0", listed);
		Assert.Contains("swap-1/e1", listed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoPatternsAtAll_ListEverything_AnEmptyListNothing_AndTheEntityCallNameIsHiddenFromARestrictedList()
	{
		string[] everything = await ListAsync(null, descending: false, includePrevious: true, includeHidden: true, excludeEntities: false, pageSize: 50).ConfigureAwait(true);
		string[] star = await ListAsync(["*"], descending: false, includePrevious: true, includeHidden: true, excludeEntities: false, pageSize: 50).ConfigureAwait(true);

		Assert.Equal(_rows.Count, everything.Length);
		Assert.Equal(everything, star);
		Assert.Contains("ec-1/e1", everything);
		Assert.Empty(await ListAsync([], descending: false, includePrevious: true, includeHidden: true, excludeEntities: false, pageSize: 50).ConfigureAwait(true));
		Assert.DoesNotContain("ec-1/e1", await ListAsync(["Workflow/*", "**"], descending: false, includePrevious: true, includeHidden: true, excludeEntities: false, pageSize: 50).ConfigureAwait(true));
	}

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCount_UnderARestriction_EqualsTheListedRows_ByStatus(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');
		foreach (bool includePrevious in new[] { false, true })
		{
			WorkflowCountResult counts = await ((IWorkflowStateStore)_store).CountAsync(
				new WorkflowQuery { AllowedNamePatterns = patterns, IncludePreviousExecutions = includePrevious, IncludeHidden = true },
				TestContext.Current.CancellationToken).ConfigureAwait(true);

			Dictionary<WorkflowStatus, long> expected = Allowed(patterns, includePrevious, includeHidden: true, excludeEntities: false)
				.GroupBy(static row => row.Status)
				.ToDictionary(static group => group.Key, static group => (long)group.Count());
			Assert.Equal(expected.OrderBy(static pair => pair.Key), counts.CountsByStatus.OrderBy(static pair => pair.Key));
		}
	}

	[Theory]
	[MemberData(nameof(Filters))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTrend_UnderARestriction_CountsTheNonEntityCurrentRowsThatAreListed(string filter)
	{
		ArgumentNullException.ThrowIfNull(filter);
		string[] patterns = filter.Split(',');
		foreach (bool includeHidden in new[] { false, true })
		{
			IReadOnlyList<WorkflowTrendBucket> trend = await ((IWorkflowInsightsStore)_store).GetTrendAsync(
				new WorkflowTrendQuery { TimeFrom = _base.AddHours(-2), TimeTo = _base.AddHours(2), Bucket = TimeSpan.FromHours(4), AllowedNamePatterns = patterns, IncludeHidden = includeHidden },
				TestContext.Current.CancellationToken).ConfigureAwait(true);

			Row[] counted = [.. Allowed(patterns, includePrevious: false, includeHidden, excludeEntities: true)];
			Assert.Equal(counted.Length, trend.Sum(static bucket => bucket.Created));
			Dictionary<WorkflowStatus, long> completed = counted.GroupBy(static row => row.Status).ToDictionary(static group => group.Key, static group => (long)group.Count());
			Dictionary<WorkflowStatus, long> reported = trend.SelectMany(static bucket => bucket.CompletedByStatus).GroupBy(static pair => pair.Key).ToDictionary(static group => group.Key, static group => group.Sum(static pair => pair.Value));
			Assert.Equal(completed.OrderBy(static pair => pair.Key), reported.OrderBy(static pair => pair.Key));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyPatternArrays_ForTheRoutinesThemselves_SelectNothing_AndTheDefaultSelectsEverything()
	{
		foreach (string patterns in new[] { "NULL", "ARRAY[]::TEXT[]", "ARRAY[NULL]::TEXT[]" })
		{
			Assert.Equal(0L, await ScalarAsync($"SELECT count(*) FROM workflow.fn_query_workflows(p_hub => @hub, p_include_hidden => TRUE, p_include_previous_executions => TRUE, p_name_patterns => {patterns})").ConfigureAwait(true));
			Assert.Equal(0L, await ScalarAsync($"SELECT COALESCE(sum(status_count), 0) FROM workflow.fn_count_workflows(p_hub => @hub, p_include_hidden => TRUE, p_name_patterns => {patterns})").ConfigureAwait(true));
			Assert.Equal(0L, await ScalarAsync($"SELECT COALESCE(sum(item_count), 0) FROM workflow.fn_get_workflow_trend(@hub, @from, @to, INTERVAL '4 hours', p_include_hidden => TRUE, p_name_patterns => {patterns})").ConfigureAwait(true));
		}

		Assert.Equal((long)_rows.Count, await ScalarAsync("SELECT count(*) FROM workflow.fn_query_workflows(p_hub => @hub, p_include_hidden => TRUE, p_include_previous_executions => TRUE)").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallWithThePreviousArgumentList_Positionally_StillBindsAndReturnsTheUnrestrictedAnswer()
	{
		long visible = _rows.Count(static row => row.Current && !row.Hidden);

		Assert.Equal(
			visible,
			await ScalarAsync("SELECT count(*) FROM workflow.fn_query_workflows(@hub, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, FALSE, FALSE, 1000, NULL, NULL, NULL, FALSE, FALSE)").ConfigureAwait(true));
		Assert.Equal(
			visible,
			await ScalarAsync("SELECT sum(status_count) FROM workflow.fn_count_workflows(@hub, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, FALSE, FALSE, FALSE)").ConfigureAwait(true));
		Assert.Equal(
			(long)_rows.Count(static row => row.Current && !row.Hidden && !row.Entity),
			await ScalarAsync("SELECT sum(item_count) FROM workflow.fn_get_workflow_trend(@hub, @from, @to, INTERVAL '4 hours', NULL, NULL, FALSE) WHERE completed_status IS NULL").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("fn_query_workflows")]
	[InlineData("fn_count_workflows")]
	[InlineData("fn_get_workflow_trend")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EachRoutine_HasOneSignature_ThatEndsWithTheDefaultedPatterns(string routine)
	{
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

	private List<Row> BuildRows()
	{
		string[] names = ["Orders/Ship", "Billing/Run", "Orders/Bill", "Ledger/Sync"];
		List<Row> rows = [];
		int tick = 0;
		DateTime Next() => _base.AddMilliseconds(-(++tick * 10));

		for (int g = 1; g <= 80; g++)
		{
			rows.Add(new Row($"wf-{g:D3}", "e1", names[g % 4], Next(), g % 7 == 0, g % 3 == 0 ? WorkflowStatus.Failed : WorkflowStatus.Completed, Current: true));
		}

		for (int g = 1; g <= 6; g++)
		{
			rows.Add(new Row($"@counter@{g}", "e1", "counter", Next(), Hidden: false, WorkflowStatus.Completed, Current: true));
		}

		for (int g = 1; g <= 4; g++)
		{
			rows.Add(new Row($"@ledger@{g}", "e1", "ledger", Next(), Hidden: g == 4, WorkflowStatus.Completed, Current: true));
		}

		rows.Add(new Row("ec-1", "e1", "Workflow/EntityCall", Next(), Hidden: false, WorkflowStatus.Completed, Current: true));
		rows.Add(new Row("swap-1", "e0", "Billing/Run", Next(), Hidden: false, WorkflowStatus.Failed, Current: false));
		rows.Add(new Row("swap-1", "e1", "Orders/Ship", Next(), Hidden: false, WorkflowStatus.Completed, Current: true));
		return rows;
	}

	private async Task SeedAsync(CancellationToken cancellationToken)
	{
		Row[] current = [.. _rows.Where(static row => row.Current)];
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden)
			SELECT @hub, u.instance_id, u.execution_id, u.created_at, u.status, u.hidden
			FROM unnest(@instances, @executions, @createdAts, @statuses, @hiddens) AS u(instance_id, execution_id, created_at, status, hidden)
			""",
			parameters => Bind(parameters, current),
			cancellationToken).ConfigureAwait(false);
		await ExecuteAsync(
			"""
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, completed_time, is_hidden)
			SELECT @hub, u.instance_id, u.execution_id, u.created_at, u.name, u.status, u.created_at + INTERVAL '1 second', u.hidden
			FROM unnest(@instances, @executions, @createdAts, @statuses, @hiddens, @names) AS u(instance_id, execution_id, created_at, status, hidden, name)
			""",
			parameters => Bind(parameters, [.. _rows]),
			cancellationToken).ConfigureAwait(false);

		static void Bind(NpgsqlParameterCollection parameters, Row[] rows)
		{
			_ = parameters.AddWithValue("instances", rows.Select(static row => row.InstanceId).ToArray());
			_ = parameters.AddWithValue("executions", rows.Select(static row => row.ExecutionId).ToArray());
			_ = parameters.AddWithValue("createdAts", rows.Select(static row => row.CreatedAt).ToArray());
			_ = parameters.AddWithValue("statuses", rows.Select(static row => row.Status.ToString()).ToArray());
			_ = parameters.AddWithValue("hiddens", rows.Select(static row => row.Hidden).ToArray());
			_ = parameters.AddWithValue("names", rows.Select(static row => row.Name).ToArray());
		}
	}

	/// <summary>The rows the patterns allow and the flags let through, as the routines are meant to select them.</summary>
	private IEnumerable<Row> Allowed(string[]? patterns, bool includePrevious, bool includeHidden, bool excludeEntities)
		=> _rows.Where(row => (includePrevious || row.Current)
			&& (includeHidden || !row.Hidden)
			&& !(excludeEntities && row.Entity)
			&& (patterns is null || WorkflowNamePatterns.IsExecutionAllowed(patterns, row.Name, row.InstanceId)));

	private string[] Expected(string[] patterns, bool descending, bool includePrevious, bool includeHidden, bool excludeEntities)
	{
		IEnumerable<Row> allowed = Allowed(patterns, includePrevious, includeHidden, excludeEntities);
		return [.. (descending ? allowed.OrderByDescending(static row => row.CreatedAt) : allowed.OrderBy(static row => row.CreatedAt)).Select(static row => $"{row.InstanceId}/{row.ExecutionId}")];
	}

	/// <summary>Reads every page of a query through the store and returns <c>instance/execution</c> for each row, in the order read.</summary>
	private async Task<string[]> ListAsync(string[]? patterns, bool descending, bool includePrevious, bool includeHidden, bool excludeEntities, int pageSize)
	{
		List<string> listed = [];
		string? token = null;
		do
		{
			WorkflowQueryResult page = await ((IWorkflowStateStore)_store).QueryAsync(
				new WorkflowQuery
				{
					AllowedNamePatterns = patterns,
					SortDescending = descending,
					IncludePreviousExecutions = includePrevious,
					IncludeHidden = includeHidden,
					ExcludeEntities = excludeEntities,
					PageSize = pageSize,
					ContinuationToken = token,
				},
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			listed.AddRange(page.Instances.Select(static snapshot => $"{snapshot.Instance.InstanceId}/{snapshot.Instance.ExecutionId}"));
			token = page.ContinuationToken;
		}
		while (token is not null);

		return [.. listed];
	}

	private async Task<long> ScalarAsync(string sql)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			if (sql.Contains("@from", StringComparison.Ordinal))
			{
				_ = command.Parameters.AddWithValue("from", _base.AddHours(-2));
				_ = command.Parameters.AddWithValue("to", _base.AddHours(2));
			}

			return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
		}
	}

	private async Task ExecuteAsync(string sql, Action<NpgsqlParameterCollection>? bind, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = _fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			if (bind is not null)
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
				bind(command.Parameters);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>One seeded execution; an entity is an instance whose id is <c>@name@key</c>.</summary>
	private sealed record Row(string InstanceId, string ExecutionId, string Name, DateTime CreatedAt, bool Hidden, WorkflowStatus Status, bool Current)
	{
		public bool Entity => EntityInstanceId.IsEntity(InstanceId);
	}
}
