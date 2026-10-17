// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves this provider's workflow-query continuation-token codec rejects tokens it did not issue.
/// </summary>
/// <remarks>
/// <strong>Provider-side rather than in the conformance kit, deliberately.</strong> The SPI documents the token as
/// opaque and its encoding as the provider's business, so there is no cross-provider contract to assert beyond
/// "a token you did not issue is an error" — and the interesting cases are the specific layers of *this* codec.
/// <para>
/// This token carries a JSON body, unlike the entity query's bare instance id, so it can fail after base64
/// succeeds. Both layers are covered here because they throw different exception types and a codec that wrapped
/// only one would still leak the other.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlWorkflowQueryTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStateStore Store => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"query-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_ExecutionsOfOneInstanceCreatedAtTheSameTime_ArePagedWithoutLoss(bool descending)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertRunsAsync(1, ct).ConfigureAwait(true);
		await ExecuteAsync("""
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT hub, instance_id, 'earlier', execution_created_at, name, 'ContinuedAsNew' FROM workflow.executions WHERE hub = @hub
			""", ct).ConfigureAwait(true);

		List<string> read = [];
		string? token = null;
		do
		{
			WorkflowQueryResult page = await Store.QueryAsync(
				new WorkflowQuery { PageSize = 1, IncludePreviousExecutions = true, SortDescending = descending, ContinuationToken = token },
				ct).ConfigureAwait(true);
			read.AddRange(page.Instances.Select(snapshot => snapshot.Instance.ExecutionId!));
			token = page.ContinuationToken;
		}
		while (token is not null && read.Count < 10);

		Assert.Equal(["current", "earlier"], read.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("fn_query_workflows(@hub, p_continuation_created_at => CURRENT_TIMESTAMP)")]
	[InlineData("fn_query_workflows(@hub, p_continuation_instance_id => 'a')")]
	[InlineData("fn_get_child_workflows(@hub, 'parent', ARRAY['execution'], 10, p_continuation_created_at => CURRENT_TIMESTAMP)")]
	[InlineData("fn_get_child_workflows(@hub, 'parent', ARRAY['execution'], 10, p_continuation_instance_id => 'a')")]
	[InlineData("fn_get_workflow_trend(@hub, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, INTERVAL '0')")]
	[InlineData("fn_get_workflow_trend(@hub, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, INTERVAL '-1 hour')")]
	[InlineData("fn_get_workflow_trend(@hub, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, NULL)")]
	[InlineData("fn_get_workflow_trend(@hub, NULL, CURRENT_TIMESTAMP, INTERVAL '1 hour')")]
	[InlineData("fn_get_workflow_trend(@hub, CURRENT_TIMESTAMP, NULL, INTERVAL '1 hour')")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReadWithAnArgumentThatCannotBeAnswered_IsRefused(string call)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"SELECT * FROM workflow.{call}", ct)).ConfigureAwait(true);

		Assert.Equal("22023", exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_PageSizeAboveTheLimit_ReturnsAThousandAndContinues()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertRunsAsync(1001, ct).ConfigureAwait(true);

		WorkflowQueryResult first = await Store.QueryAsync(new WorkflowQuery { PageSize = int.MaxValue }, ct).ConfigureAwait(true);
		WorkflowQueryResult second = await Store.QueryAsync(
			new WorkflowQuery { PageSize = int.MaxValue, ContinuationToken = first.ContinuationToken }, ct).ConfigureAwait(true);

		Assert.Equal(1000, first.Instances.Count);
		Assert.NotNull(first.ContinuationToken);
		Assert.Single(second.Instances);
		Assert.Null(second.ContinuationToken);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryChildWorkflows_PageSizeAboveTheLimit_ReturnsAThousandAndContinues()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertRunsAsync(1001, ct).ConfigureAwait(true);
		IWorkflowInsightsStore insights = _store;

		WorkflowQueryResult first = await insights.QueryChildWorkflowsAsync("parent", ["parent-execution"], int.MaxValue, null, ct).ConfigureAwait(true);

		Assert.Equal(1000, first.Instances.Count);
		Assert.NotNull(first.ContinuationToken);
	}

	[Theory]
	[InlineData("fn_query_workflows(@hub, p_page_size => NULL)", 100L)]
	[InlineData("fn_query_workflows(@hub, p_page_size => 0)", 1L)]
	[InlineData("fn_get_recent_runs(@hub, 'Name', NULL)", 100L)]
	[InlineData("fn_get_recent_runs(@hub, 'Name', -1)", 1L)]
	[InlineData("fn_get_recent_runs(@hub, 'Name', 5000)", 1000L)]
	[InlineData("fn_get_child_workflows(@hub, 'parent', ARRAY['parent-execution'], NULL)", 100L)]
	[InlineData("fn_get_child_workflows(@hub, 'parent', ARRAY['parent-execution'], 0)", 1L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMissingOrOutOfRangeSize_IsBounded(string call, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertRunsAsync(1001, ct).ConfigureAwait(true);

		NpgsqlCommand count = fixture.DataSource.CreateCommand($"SELECT count(*) FROM workflow.{call}");
		await using (count.ConfigureAwait(true))
		{
			_ = count.Parameters.AddWithValue("hub", _store.HubName);
			Assert.Equal(expected, await count.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData(false, new[] { "visible false" })]
	[InlineData(true, new[] { "hidden true", "visible false" })]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAndCount_LeaveAHiddenInstanceOut_UnlessAsked(bool includeHidden, string[] expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("hidden", hidden: true, ct).ConfigureAwait(true);
		await CreateAsync("visible", hidden: false, ct).ConfigureAwait(true);
		WorkflowQuery query = new() { IncludeHidden = includeHidden };

		WorkflowQueryResult result = await Store.QueryAsync(query, ct).ConfigureAwait(true);
		WorkflowCountResult counts = await Store.CountAsync(query, ct).ConfigureAwait(true);

		Assert.Equal(
			expected,
			result.Instances.Select(snapshot => $"{snapshot.Instance.InstanceId} {(snapshot.IsHidden ? "true" : "false")}").Order(StringComparer.Ordinal));
		Assert.Equal(expected.Length, counts.CountsByStatus.Values.Sum());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReadByInstanceId_ReturnsTheInstance_HiddenOrNot_WithItsFlag(bool hidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("one", hidden, ct).ConfigureAwait(true);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync("one", null, ct).ConfigureAwait(true);
		IReadOnlyList<WorkflowSnapshot> executions = await Store.GetAllExecutionStatesAsync("one", ct).ConfigureAwait(true);

		Assert.Equal(hidden, state?.IsHidden);
		Assert.Equal(hidden, Assert.Single(executions).IsHidden);
	}

	private Task CreateAsync(string instanceId, bool hidden, CancellationToken cancellationToken)
		=> ((IWorkflowStore)_store).CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Name",
				Version = "1.0",
				StartMessagePayload = "start",
				DedupeStatuses = [],
				IsHidden = hidden,
			},
			cancellationToken);

	/// <summary>Inserts completed children of one parent, each with one execution, all created at the same instant.</summary>
	private Task InsertRunsAsync(int count, CancellationToken cancellationToken)
		=> ExecuteAsync($"""
			WITH created AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, 'run-' || g, 'current', date_trunc('second', CURRENT_TIMESTAMP), 'Completed' FROM generate_series(1, {count}) AS g
				RETURNING hub, instance_id, current_execution_id, current_execution_created_at
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, parent_instance_id, parent_execution_id)
			SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'Name', 'Completed', 'parent', 'parent-execution' FROM created
			""", cancellationToken);

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[Theory]
	[InlineData(false, "run-2", "run-3")]
	[InlineData(true, "run-1", null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_ATokenWithoutAnExecutionId_ContinuesAfterTheInstance(bool descending, string first, string? second)
	{
		// The shape a token had before the execution id was part of the key.
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertRunsAsync(3, ct).ConfigureAwait(true);
		WorkflowSnapshot any = (await Store.QueryAsync(new WorkflowQuery { PageSize = 1 }, ct).ConfigureAwait(true)).Instances[0];
		string after = descending ? "run-2" : "run-1";
		string json = $$"""
			{"ExecutionCreatedAt":"{{any.CreatedTime:O}}","InstanceId":"{{after}}","Descending":{{(descending ? "true" : "false")}}}
			""";
		string token = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

		WorkflowQueryResult result = await Store.QueryAsync(
			new WorkflowQuery { SortDescending = descending, IncludePreviousExecutions = true, ContinuationToken = token },
			ct).ConfigureAwait(true);

		string[] expected = second is null ? [first] : [first, second];
		Assert.Equal(expected, result.Instances.Select(snapshot => snapshot.Instance.InstanceId));
	}

	[Theory]
	// Fails in the base64 layer.
	[InlineData("!!!not-base64!!!")]
	// Valid base64 whose bytes are not JSON at all: "hello there".
	[InlineData("aGVsbG8gdGhlcmU")]
	// Valid base64 of the JSON null literal, which cannot become a value type.
	[InlineData("bnVsbA")]
	// Valid base64 of well-formed JSON that is not this payload: {"nope":1}.
	[InlineData("eyJub3BlIjoxfQ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_TamperedContinuationToken_ThrowsTheStoresOwnExceptionType(string token)
	{
		// A token arrives from outside the process — a paging client, a URL, an operator retyping one — so a mangled
		// one is an input error, not a bug, and must not surface as a raw FormatException or JsonException from the
		// codec. Each case below reaches a different layer, so a partial fix fails at least one of them.
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<WorkflowStoreException>(
			() => Store.QueryAsync(new WorkflowQuery { ContinuationToken = token }, ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_ATokenWithoutASortDirection_IsReadAsOldestFirst()
	{
		// The shape a token had before the direction was recorded in it. A client paging across an upgrade presents one.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string token = Convert.ToBase64String("""{"ExecutionCreatedAt":"2026-01-01T00:00:00Z","InstanceId":"i"}"""u8.ToArray())
			.Replace('+', '-').Replace('/', '_').TrimEnd('=');

		WorkflowQueryResult result = await Store.QueryAsync(new WorkflowQuery { ContinuationToken = token }, ct).ConfigureAwait(true);

		Assert.Empty(result.Instances);
		await Assert.ThrowsAsync<ContinuationTokenMismatchException>(
			() => Store.QueryAsync(new WorkflowQuery { ContinuationToken = token, SortDescending = true }, ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_NoContinuationToken_IsTheFirstPageRatherThanAnError()
	{
		// The guard against a codec that rejects everything: every assertion above would pass if it did.
		CancellationToken ct = TestContext.Current.CancellationToken;

		WorkflowQueryResult result = await Store.QueryAsync(new WorkflowQuery(), ct).ConfigureAwait(true);

		Assert.Empty(result.Instances);
	}
}
