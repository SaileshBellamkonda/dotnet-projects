// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves which optional facets the PostgreSQL store declares. A caller finds one by testing the store's type, so a
/// facet missing from the declaration is silently never used, however complete the members behind it are. Beside them,
/// what the schema's step and create routines refuse and leave alone, which the store's own calls cannot all express.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlWorkflowStoreFacetTests(PostgreSqlContainerFixture fixture)
{
	[Theory]
	[InlineData(typeof(IWorkflowStoreMaintenance))]
	[InlineData(typeof(IWorkAvailableSignal))]
	[InlineData(typeof(IWorkflowEntityStore))]
	[InlineData(typeof(IWorkflowInsightsStore))]
	[InlineData(typeof(IWorkflowApprovalStore))]
	[InlineData(typeof(IWorkflowStepQueueStore))]
	[InlineData(typeof(IWorkflowLogStore))]
	[InlineData(typeof(IWorkflowWorkerRegistry))]
	[InlineData(typeof(IWorkflowChangeFeed))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheStore_DeclaresTheFacet(Type facet)
	{
		ArgumentNullException.ThrowIfNull(facet);

		Assert.True(facet.IsAssignableFrom(typeof(PostgreSqlWorkflowStore)), $"{nameof(PostgreSqlWorkflowStore)} does not declare {facet.Name}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheStore_ClaimsItCanReviveForARunAgain()
	{
		// The conformance cases skip a store that does not claim this, so losing the claim would pass them silently.
		// Nothing here opens a connection.
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=localhost");
		await using (dataSource.ConfigureAwait(true))
		{
			PostgreSqlWorkflowStore store = new(dataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = "facets" }), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				Assert.True(((IWorkflowMessageTransport)store).CanReviveForRerun);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanupAsync_WithoutAnIdList_Throws_RatherThanDeletingEveryEntityThatMatches()
	{
		// The procedure reads a NULL list as "every entity that qualifies", so the store has to refuse one before it
		// asks. The refusal comes before a connection is opened, which nothing here can do: the host does not exist.
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=localhost");
		await using (dataSource.ConfigureAwait(true))
		{
			PostgreSqlWorkflowStore store = new(dataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = "facets" }), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				IWorkflowEntityStore entities = store;

				await Assert.ThrowsAsync<ArgumentNullException>(
					() => entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = null! }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UnknownStatusInsert_IsRejectedByTheNamedCheck()
	{
		// The store takes the CLR enum and cannot send a name the database does not know, so only raw SQL can.
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			VALUES ('facets', 'unknown-status', 'execution', CURRENT_TIMESTAMP, 'NotAStatus')
			""");
		await using (command.ConfigureAwait(true))
		{
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
			Assert.Equal("chk_instances_run_status", exception.ConstraintName);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WithoutAFilter_Throws()
	{
		// Nothing here opens a connection: a watch connects when it is enumerated, and these never are.
		ChangeFeedStore feed = new();
		await using (feed.ConfigureAwait(false))
		{
			Assert.Throws<ArgumentNullException>(() => feed.Facet.WatchAsync(null!, TestContext.Current.CancellationToken));
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_ForAnInstanceThatIsBlank_Throws(string instanceId)
	{
		ChangeFeedStore feed = new();
		await using (feed.ConfigureAwait(false))
		{
			Assert.Throws<ArgumentException>(() => feed.Facet.WatchAsync(new WorkflowChangeFilter { InstanceId = instanceId }, TestContext.Current.CancellationToken));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterTheStoreIsDisposed_Throws()
	{
		ChangeFeedStore feed = new();
		await feed.DisposeAsync().ConfigureAwait(true);

		Assert.Throws<ObjectDisposedException>(() => feed.Facet.WatchAsync(new WorkflowChangeFilter(), TestContext.Current.CancellationToken));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WhenNobodyEnumerates_OpensNoConnection_AndStopAndDisposeAreHarmless()
	{
		ChangeFeedStore feed = new();
		await using (feed.ConfigureAwait(false))
		{
			_ = feed.Facet.WatchAsync(new WorkflowChangeFilter { InstanceId = "an-instance" }, TestContext.Current.CancellationToken);

			await feed.Store.StopAsync(isForced: true, TestContext.Current.CancellationToken);
			await feed.Store.StopAsync(isForced: true, TestContext.Current.CancellationToken);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_WithANullLockToken_IsRefusedAsALostLease()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-step-token-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await ScheduleStepAsync(store, "instance", ct).ConfigureAwait(true);

			// The store's completion always carries a token, so the procedure is called directly against the unclaimed step.
			Guid messageId = await ScalarAsync<Guid>(hub, "SELECT message_id FROM workflow.step_messages WHERE hub = @hub", ct).ConfigureAwait(true);
			NpgsqlCommand command = fixture.DataSource.CreateCommand("CALL workflow.sp_complete_step(@hub, @message, NULL, 'instance', 'response', NULL)");
			await using (command.ConfigureAwait(true))
			{
				_ = command.Parameters.AddWithValue("hub", hub);
				_ = command.Parameters.AddWithValue("message", messageId);

				PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

				Assert.Equal("DT001", refused.SqlState);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_RespondingToALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-step-leased-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowStore spi = store;
			await ScheduleStepAsync(store, "instance", ct).ConfigureAwait(true);
			StepClaim step = (await spi.TryClaimStepAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;
			await spi.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "event" }], ct).ConfigureAwait(true);
			Assert.NotNull(await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true));

			await spi.CompleteStepAsync(
				new StepCompletion
				{
					MessageId = step.MessageId,
					LockToken = step.LockToken,
					Response = new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "response" },
				},
				ct).ConfigureAwait(true);

			Assert.True(await ScalarAsync<bool>(hub, "SELECT visible_at = locked_until FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_WithANullDedupeList_DoesNotReplaceALiveInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-dedupe-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);

			// The store always sends an array, so the procedure is called directly.
			NpgsqlCommand command = fixture.DataSource.CreateCommand(
				"CALL workflow.sp_create_workflow(@hub, 'instance', 'second', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL)");
			await using (command.ConfigureAwait(true))
			{
				_ = command.Parameters.AddWithValue("hub", hub);

				PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

				Assert.Equal("DT002", refused.SqlState);
			}

			Assert.Equal("first", await ScalarAsync<string>(hub, "SELECT current_execution_id FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("ARRAY['Completed', NULL]")]
	[InlineData("ARRAY[NULL]::TEXT[]")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_WithANullDedupeStatus_IsRefused_AndDeletesNothing(string dedupeStatuses)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-dedupe-element-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await ScheduleStepAsync(store, "instance", ct).ConfigureAwait(true);

			// The store builds the array from an enumeration, so the procedure is called directly.
			NpgsqlCommand command = fixture.DataSource.CreateCommand(
				$"CALL workflow.sp_create_workflow(@hub, 'instance', 'second', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, {dedupeStatuses})");
			await using (command.ConfigureAwait(true))
			{
				_ = command.Parameters.AddWithValue("hub", hub);

				PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

				Assert.Equal("DT005", refused.SqlState);
			}

			Assert.Equal("first", await ScalarAsync<string>(hub, "SELECT current_execution_id FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
			Assert.Equal(1L, await ScalarAsync<long>(hub, "SELECT count(*) FROM workflow.step_messages WHERE hub = @hub", ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData(false, false, 60, "DT001")]
	[InlineData(false, true, null, "22023")]
	[InlineData(false, true, 0, "22023")]
	[InlineData(false, true, -1, "22023")]
	[InlineData(true, false, 60, "DT001")]
	[InlineData(true, true, null, "22023")]
	[InlineData(true, true, 0, "22023")]
	[InlineData(true, true, -1, "22023")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewingALock_WithoutATokenOrAPositiveLease_IsRefused(bool step, bool claimed, int? leaseSeconds, string expectedState)
	{
		// The store always holds a token and a configured lease, so the procedures are called directly. An unclaimed row has
		// a NULL token of its own, which a NULL token would otherwise match.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"facet-renew-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = await StartStoreAsync(hub, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowStore spi = store;
			Guid? token = null;
			if (step)
			{
				await ScheduleStepAsync(store, "instance", ct).ConfigureAwait(true);
				if (claimed)
				{
					token = Guid.Parse((await spi.TryClaimStepAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!.LockToken);
				}
			}
			else
			{
				await CreateInstanceAsync(store, "instance", ct).ConfigureAwait(true);
				if (claimed)
				{
					token = Guid.Parse((await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!.LockToken);
				}
			}

			string call = "CALL workflow.sp_renew_workflow_lock(@hub, 'instance', @token, @lease, NULL)";
			if (step)
			{
				// A CALL argument cannot be a subquery.
				Guid messageId = await ScalarAsync<Guid>(hub, "SELECT message_id FROM workflow.step_messages WHERE hub = @hub", ct).ConfigureAwait(true);
				call = $"CALL workflow.sp_renew_step_lock(@hub, '{messageId}', @token, @lease, NULL)";
			}

			NpgsqlCommand command = fixture.DataSource.CreateCommand(call);
			await using (command.ConfigureAwait(true))
			{
				_ = command.Parameters.AddWithValue("hub", hub);
				command.Parameters.Add(new NpgsqlParameter("token", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = token is { } held ? held : DBNull.Value });
				command.Parameters.Add(new NpgsqlParameter("lease", NpgsqlTypes.NpgsqlDbType.Interval)
				{
					Value = leaseSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : DBNull.Value,
				});

				PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

				Assert.Equal(expectedState, refused.SqlState);
			}
		}
	}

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

	private static Task CreateInstanceAsync(IWorkflowStore store, string instanceId, CancellationToken cancellationToken)
		=> store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = "first",
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Name",
				Version = "1.0",
				StartMessagePayload = "start",
				DedupeStatuses = [],
			},
			cancellationToken);

	/// <summary>Creates an instance and checkpoints its first turn, which schedules one step and releases the claim.</summary>
	private static async Task ScheduleStepAsync(IWorkflowStore store, string instanceId, CancellationToken cancellationToken)
	{
		await CreateInstanceAsync(store, instanceId, cancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = (await store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false))!;
		await store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = claim.ExecutionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = "step" }],
				State = null,
			},
			cancellationToken).ConfigureAwait(false);
	}

	private async Task<T> ScalarAsync<T>(string hub, [StringSyntax("sql")] string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", hub);
			return (T)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	/// <summary>A store over a data source nothing ever connects to, and its change feed facet.</summary>
	private sealed class ChangeFeedStore : IAsyncDisposable
	{
		private readonly NpgsqlDataSource _dataSource = NpgsqlDataSource.Create("Host=localhost");

		internal ChangeFeedStore()
		{
			Store = new PostgreSqlWorkflowStore(_dataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = "facets" }), NullLogger<PostgreSqlWorkflowStore>.Instance);
		}

		internal PostgreSqlWorkflowStore Store { get; }

		internal IWorkflowChangeFeed Facet => Store;

		public async ValueTask DisposeAsync()
		{
			await Store.DisposeAsync().ConfigureAwait(false);
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}
	}
}
