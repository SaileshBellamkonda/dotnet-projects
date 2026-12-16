// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlWorkflowStoreFacetTests
{
	[Theory]
	[InlineData("ghost", null)]
	[InlineData("instance", "ghost")]
	[InlineData("ghost", "first")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStateReadThatFindsNothing_RecordsNoAccess(string instanceId, string? executionId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-state-audit-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);
			IWorkflowStateStore states = store;
			const string RECORDED_SQL = "SELECT count(*) FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND primary_key_data ->> 'hub' = @hub";

			Assert.Null(await states.GetWorkflowStateAsync(instanceId, executionId, ct).ConfigureAwait(true));
			Assert.Equal(0L, await ScalarAsync<long>(hub, RECORDED_SQL, ct).ConfigureAwait(true));

			// A read that returns the row records it.
			Assert.NotNull(await states.GetWorkflowStateAsync("instance", executionId: null, ct).ConfigureAwait(true));
			Assert.Equal(1L, await ScalarAsync<long>(hub, RECORDED_SQL, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AppendLogs_ToACappedStream_DoesNotWriteTheStreamRow()

	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"capped-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);
			await AppendAsync(store, 2, ct).ConfigureAwait(true);
			const string VERSION_SQL = "SELECT xmin::TEXT || '/' || xmax::TEXT FROM workflow.log_streams WHERE hub = @hub";
			string before = await ScalarAsync<string>(hub, VERSION_SQL, ct).ConfigureAwait(true);
			Assert.True(await ScalarAsync<bool>(hub, "SELECT is_capped FROM workflow.log_streams WHERE hub = @hub", ct).ConfigureAwait(true));

			await AppendAsync(store, 1, ct).ConfigureAwait(true);

			Assert.Equal(before, await ScalarAsync<string>(hub, VERSION_SQL, ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("fn_get_logs(@hub, 'instance', 'first', p_page_size => NULL)", 100L)]
	[InlineData("fn_get_logs(@hub, 'instance', 'first', p_page_size => 0)", 1L)]
	[InlineData("fn_get_logs(@hub, 'instance', 'first', p_page_size => 100000)", 1000L)]
	[InlineData("fn_get_history_page(@hub, 'instance', 'first', p_page_size => NULL)", 1100L)]
	[InlineData("fn_get_history_page(@hub, 'instance', 'first', p_page_size => -1)", 1L)]
	[InlineData("fn_get_history_page(@hub, 'instance', 'first', p_page_size => 100000)", 1001L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APageRead_IsBounded_AndAHistoryPageWithoutASizeStaysWhole(string call, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"bounds-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);
			_ = await ScalarAsync<long>(hub, """
				WITH stream AS (
					INSERT INTO workflow.log_streams (hub, instance_id, execution_id, execution_created_at, last_sequence_number)
					SELECT hub, instance_id, execution_id, execution_created_at, 1100 FROM workflow.executions WHERE hub = @hub
				), entries AS (
					INSERT INTO workflow.log_entries (hub, instance_id, execution_id, sequence_number, logged_at, log_level, category, event_id, message_text)
					SELECT @hub, 'instance', 'first', g, CURRENT_TIMESTAMP, 2, 'category', 0, 'message' FROM generate_series(1, 1100) AS g
				), events AS (
					INSERT INTO workflow.history (hub, instance_id, execution_id, execution_created_at, sequence_number, payload)
					SELECT e.hub, e.instance_id, e.execution_id, e.execution_created_at, g, 'event'
					FROM workflow.executions AS e CROSS JOIN generate_series(1, 1100) AS g
					WHERE e.hub = @hub
				)
				SELECT 0::BIGINT
				""", ct).ConfigureAwait(true);

			Assert.Equal(expected, await ScalarAsync<long>(hub, $"SELECT count(*) FROM workflow.{call}", ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("", 1000L)]
	[InlineData(", p_limit => NULL", 1000L)]
	[InlineData(", p_limit => 0", 1L)]
	[InlineData(", p_limit => 3", 3L)]
	[InlineData(", p_limit => 5000", 1000L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAllExecutionStates_IsBounded(string limit, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"executions-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);
			_ = await ScalarAsync<long>(hub, """
				WITH more AS (
					INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
					SELECT e.hub, e.instance_id, 'more-' || g, e.execution_created_at, e.name, 'ContinuedAsNew'
					FROM workflow.executions AS e CROSS JOIN generate_series(1, 1000) AS g
					WHERE e.hub = @hub
				)
				SELECT 0::BIGINT
				""", ct).ConfigureAwait(true);

			Assert.Equal(expected, await ScalarAsync<long>(hub, $"SELECT count(*) FROM workflow.fn_get_all_execution_states(@hub, 'instance'{limit})", ct).ConfigureAwait(true));
		}
	}

	private static Task AppendAsync(IWorkflowLogStore logs, int count, CancellationToken cancellationToken)
		=> logs.AppendLogsAsync(
			new WorkflowLogAppendRequest
			{
				InstanceId = "instance",
				ExecutionId = "first",
				Entries = [.. Enumerable.Range(0, count).Select(index => new WorkflowLogEntry
				{
					Timestamp = DateTime.UtcNow,
					Level = WorkflowLogLevel.Information,
					Category = "category",
					Message = $"message {index}",
				})],
				MaxEntriesPerExecution = 1,
			},
			cancellationToken);

	/// <summary>Starts a store on a hub of its own, whose claims outlast the test.</summary>
	private async Task<PostgreSqlWorkflowStore> StartStoreAsync(string hub, CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = new(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = hub, EnableListenNotify = false, LeaseDuration = TimeSpan.FromMinutes(10) }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await store.StartAsync(cancellationToken).ConfigureAwait(false);
		return store;
	}

	[Theory]
	[InlineData(DateTimeKind.Unspecified)]
	[InlineData(DateTimeKind.Local)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATimeOfAnotherKind_IsStoredAsTheUtcInstantItNames(DateTimeKind kind)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		// A session far from UTC, so that a time sent without its zone would be stored somewhere else.
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.ConnectionString + ";Timezone=Asia/Kolkata");
		await using (dataSource.ConfigureAwait(true))
		{
			PostgreSqlWorkflowStore store = new(dataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = $"kinds-{Guid.NewGuid():N}" }), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
				IWorkflowStore engine = store;

				// Whole seconds: the database keeps microseconds, a DateTime ticks.
				DateTime now = new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
				DateTime As(DateTime utc) => kind == DateTimeKind.Local ? utc.ToLocalTime() : DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);

				await engine.CreateWorkflowAsync(
					new CreateWorkflowRequest
					{
						InstanceId = "instance",
						ExecutionId = "first",
						ExecutionCreatedAt = As(now),
						Name = "Name",
						Version = "1.0",
						StartMessagePayload = "start",
						ScheduledStartTime = As(now.AddMinutes(-1)),
						DedupeStatuses = [],
					},
					ct).ConfigureAwait(true);
				WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(30), ct).ConfigureAwait(true))!;
				Assert.Equal(now, claim.ExecutionCreatedAt);

				await engine.CheckpointWorkflowAsync(
					new WorkflowStoreCheckpoint
					{
						InstanceId = "instance",
						ExecutionId = "first",
						ExecutionCreatedAt = As(now),
						LockToken = claim.LockToken,
						NewHistoryEvents = [],
						ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
						WorkflowMessages = [],
						TimerMessages = [new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "timer", AvailableAt = As(now.AddDays(1)) }],
						StepMessages = [new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "step", AvailableAt = As(now.AddDays(1)) }],
						State = new WorkflowSnapshot
						{
							Instance = new WorkflowInstanceId { InstanceId = "instance", ExecutionId = "first" },
							Name = "Name",
							Version = "1.0",
							Status = WorkflowStatus.Completed,
							CreatedTime = As(now),
							LastUpdatedTime = As(now),
							ScheduledStartTime = As(now.AddMinutes(-1)),
							CompletedTime = As(now.AddMinutes(2)),
						},
					},
					ct).ConfigureAwait(true);
				await engine.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "late", AvailableAt = As(now.AddDays(1)) }], ct).ConfigureAwait(true);

				WorkflowSnapshot state = (await ((IWorkflowStateStore)store).GetWorkflowStateAsync("instance", executionId: null, ct).ConfigureAwait(true))!;
				Assert.Equal(now, state.CreatedTime);
				Assert.Equal(now.AddMinutes(-1), state.ScheduledStartTime);
				Assert.Equal(now.AddMinutes(2), state.CompletedTime);
				Assert.Equal(3L, await ScalarAsync<long>(
					store.HubName,
					$"""
					SELECT (SELECT count(*) FROM workflow.messages WHERE hub = @hub AND available_at = '{now.AddDays(1):O}')
						+ (SELECT count(*) FROM workflow.step_messages WHERE hub = @hub AND available_at = '{now.AddDays(1):O}')
					""",
					ct).ConfigureAwait(true));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APageSizeBeyondTheMaximum_IsLoweredToIt_AndTheFullPageStillHasAToken()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = $"pages-{Guid.NewGuid():N}", MaxPageSize = 2 }), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			foreach (string instanceId in (string[])["a", "b", "c"])
			{
				await CreateInstanceAsync(store, instanceId, ct).ConfigureAwait(true);
			}

			IWorkflowStateStore states = store;
			WorkflowQueryResult first = await states.QueryAsync(new WorkflowQuery { PageSize = int.MaxValue }, ct).ConfigureAwait(true);
			WorkflowQueryResult second = await states.QueryAsync(new WorkflowQuery { PageSize = int.MaxValue, ContinuationToken = first.ContinuationToken }, ct).ConfigureAwait(true);

			Assert.Equal(2, first.Instances.Count);
			Assert.NotNull(first.ContinuationToken);
			Assert.Single(second.Instances);
			Assert.Null(second.ContinuationToken);
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1001)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AMaxPageSizeTheSchemaCannotServe_IsRefused(int maxPageSize)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new PostgreSqlWorkflowStoreOptions { HubName = "facets", MaxPageSize = maxPageSize });
}
