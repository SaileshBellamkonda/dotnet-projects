// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the two claim-path guarantees a durable entity depends on — a bounded, deterministically-ordered
/// message batch — and the bootstrap gate that keeps repeated signalling from leaking execution rows.
/// </summary>
/// <remarks>
/// Every assertion here is about something that fails <em>silently</em>. An unbounded claim looks perfect until a
/// fan-out hands a worker a hundred thousand payloads at once; an unordered batch applies <c>set</c> after
/// <c>add</c> only sometimes; a leaked execution row is invisible until partition retention quietly stops
/// reclaiming anything. None of the three raises, and none is observable from the SPI's own return values, so
/// they are asserted against the tables directly.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlClaimBoundsTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_DeliversAtMostTheConfiguredBound_AndTheRemainderSurvivesForTheNextClaim()
	{
		// The bound is on what a claim INGESTS, and progress comes from CHECKPOINTING it, not from claiming:
		// a claim only reads the inbox, so re-claiming without checkpointing deliberately re-reads the very
		// same head of the queue. That is what makes the drain safe — a worker that died mid-batch loses
		// nothing — and it is why the bound is only useful to a caller that commits what it took.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"claimbound-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 4);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
			await SeedInstanceAsync(spi, instanceId, ct).ConfigureAwait(true);
			await SendSignalsAsync(spi, instanceId, count: 10, ct).ConfigureAwait(true);

			// 11 queued, not 10: the seed's own start message is in the inbox too, and the bound counts
			// messages rather than signals.
			Assert.Equal(11, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));

			WorkflowClaim first = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;
			Assert.Equal(4, first.Messages.Count);

			await CheckpointConsumingAsync(spi, instanceId, first, ct).ConfigureAwait(true);
			Assert.Equal(7, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));

			// The instance re-revealed itself: the checkpoint recomputes visibility from a fresh scan of its own
			// inbox, so the remainder needs no continuation marker and nobody has to re-send anything.
			WorkflowClaim second = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;
			Assert.Equal(4, second.Messages.Count);

			// The second batch is genuinely the REST. A claim that kept returning the head of the queue would
			// drain nothing and loop forever, which is the failure this bound could otherwise introduce.
			Assert.Empty(first.Messages.Select(m => m.MessageId).Intersect(second.Messages.Select(m => m.MessageId)));

			await CheckpointConsumingAsync(spi, instanceId, second, ct).ConfigureAwait(true);
			Assert.Equal(3, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));

			WorkflowClaim third = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;
			Assert.Equal(3, third.Messages.Count);
			await CheckpointConsumingAsync(spi, instanceId, third, ct).ConfigureAwait(true);

			// Fully drained, and nothing was lost on the way: 11 in, 11 consumed across three bounded batches.
			Assert.Equal(0, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_WithNoBound_DeliversEverything()
	{
		// The bound is opt-out, and opting out has to restore exactly the previous behaviour.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"claimunbound-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
			await SeedInstanceAsync(spi, instanceId, ct).ConfigureAwait(true);
			await SendSignalsAsync(spi, instanceId, count: 10, ct).ConfigureAwait(true);

			WorkflowClaim claim = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;

			Assert.Equal(11, claim.Messages.Count);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_DeliversMessagesInSendOrder()
	{
		// An entity applies its batch sequentially, so batch order IS operation order. Without the aggregate's
		// explicit ORDER BY this passes or fails on whatever plan the executor picked.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"claimorder-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("ordered", Guid.NewGuid().ToString("N"));
			await SeedInstanceAsync(spi, instanceId, ct).ConfigureAwait(true);

			// Sent one at a time so each row gets a distinct CREATED_AT — the tiebreaker that makes the order
			// approximate send order rather than merely deterministic.
			for (int index = 0; index < 12; index++)
			{
				await spi.SendMessagesAsync(
					[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = Signal(index) }],
					ct).ConfigureAwait(true);
			}

			WorkflowClaim claim = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;

			// Skips the seed's start message, which was sent first and therefore sorts first.
			List<string> delivered = [.. claim.Messages.Select(m => m.Payload).Where(p => p.Contains("\"index\"", StringComparison.Ordinal))];
			Assert.Equal([.. Enumerable.Range(0, 12).Select(Signal)], delivered);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ToAnAlreadyExistingInstance_AddsNoExecutionRow()
	{
		// The leak this guards: a bootstrap's execution id is minted fresh per message, so the EXECUTIONS
		// insert's own ON CONFLICT can never fire for one. Every signal to an entity that already exists would
		// add a RUN_STATUS='Pending' row nothing points at, nothing completes and nothing deletes — and one
		// such row pins its month's EXECUTIONS and HISTORY partitions against retention permanently.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"bootstrapgate-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
			await SeedInstanceAsync(spi, instanceId, ct).ConfigureAwait(true);

			long before = await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true);
			Assert.Equal(1, before);

			for (int index = 0; index < 5; index++)
			{
				await spi.SendMessagesAsync(
					[BootstrappedSignal(instanceId, index)],
					ct).ConfigureAwait(true);
			}

			Assert.Equal(before, await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ToAnAbsentInstance_StillBootstrapsExactlyOneExecution()
	{
		// The gate must not overshoot: auto-start is the whole reason the bootstrap exists, and a signal to an
		// entity nobody has addressed before still has to create it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"bootstrapnew-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("fresh", Guid.NewGuid().ToString("N"));

			Assert.Equal(0, await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true));

			await spi.SendMessagesAsync([BootstrappedSignal(instanceId, 0)], ct).ConfigureAwait(true);
			Assert.Equal(1, await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true));

			// And a second signal to the now-existing entity adds nothing further.
			await spi.SendMessagesAsync([BootstrappedSignal(instanceId, 1)], ct).ConfigureAwait(true);
			Assert.Equal(1, await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true));

			// The entity is claimable, so the gate did not cost the auto-start its instance row either.
			Assert.NotNull(await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithNoPublishedState_ConsumesMessagesAndLeavesTheInstanceUntouched()
	{
		// The SPI documents a null State as "consume and enqueue, but publish nothing". Two engine paths take
		// it — the workflow dispatcher discarding a corrupt or purged batch, and the entity dispatcher parking
		// an instance it cannot resolve — and both exist to END a redelivery loop. If the provider writes
		// defaults instead of skipping, the NOT NULL columns reject the call, the batch abandons, and the
		// instance re-reveals at its oldest message time and sorts first on every later claim: the discard path
		// becomes the redelivery loop it was written to stop.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"nullstate-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
			await SeedInstanceAsync(spi, instanceId, ct).ConfigureAwait(true);
			await SendSignalsAsync(spi, instanceId, count: 2, ct).ConfigureAwait(true);

			WorkflowClaim claim = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;

			await spi.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = claim.ExecutionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],

				// The whole point of the test: no state published at all.
				State = null,
			}, ct).ConfigureAwait(true);

			// Consumed, so the batch cannot come back...
			Assert.Equal(0, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));

			// ...and the instance survives with its prior state intact rather than being defaulted or removed.
			Assert.Equal(1, await CountExecutionsAsync(hub, instanceId, ct).ConfigureAwait(true));
			Assert.Equal("EntityHost", await NameOfAsync(hub, instanceId, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithNoPublishedState_OnAnInstanceThatNeverCommitted_Succeeds()
	{
		// The reachable-in-practice shape of the same case: an auto-started entity has an INSTANCES row and a
		// 'Pending' EXECUTIONS row but ZERO history, so the engine has no ExecutionStarted to derive a name or
		// status from and publishes nothing at all.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"nullstatenew-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.StartAsync(ct).ConfigureAwait(true);

			IWorkflowStore spi = store;
			string instanceId = EntityInstanceId.Format("never-registered", Guid.NewGuid().ToString("N"));
			await spi.SendMessagesAsync([BootstrappedSignal(instanceId, 0)], ct).ConfigureAwait(true);

			WorkflowClaim claim = (await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true))!;

			await spi.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = claim.ExecutionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],
				State = null,
			}, ct).ConfigureAwait(true);

			Assert.Equal(0, await CountMessagesAsync(hub, instanceId, ct).ConfigureAwait(true));

			// Parked, not stuck: with its inbox drained the instance is no longer claimable, so the pool moves on.
			Assert.Null(await spi.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("workflow.fn_claim_workflow(@hub, FALSE, 'probe', @lease)", null)]
	[InlineData("workflow.fn_claim_workflow(@hub, FALSE, 'probe', @lease)", 0)]
	[InlineData("workflow.fn_claim_workflow(@hub, FALSE, 'probe', @lease)", -1)]
	[InlineData("workflow.fn_claim_step(@hub, 'probe', @lease)", null)]
	[InlineData("workflow.fn_claim_step(@hub, 'probe', @lease)", 0)]
	[InlineData("workflow.fn_claim_step(@hub, 'probe', @lease)", -1)]
	[InlineData("workflow.fn_claim_approval_notice(@hub, 'probe', @lease)", null)]
	[InlineData("workflow.fn_claim_approval_notice(@hub, 'probe', @lease)", 0)]
	[InlineData("workflow.fn_claim_approval_notice(@hub, 'probe', @lease)", -1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_WithALeaseThatIsNotPositive_IsRefused(string claim, int? leaseSeconds)
	{
		// A NULL lease would leave the claimed row with no expiry, and a zero or negative one is expired the moment it is
		// granted. The store only ever passes its configured lease, so the routines are called directly.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"claimlease-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = NewStore(hub, maxMessagesPerClaim: 0);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			NpgsqlConnection connection = fixture.DataSource.CreateConnection();
			await using (connection.ConfigureAwait(true))
			{
				await connection.OpenAsync(ct).ConfigureAwait(true);

				NpgsqlCommand command = new($"SELECT * FROM {claim}", connection);
				await using (command.ConfigureAwait(true))
				{
					command.Parameters.AddWithValue("hub", hub);
					command.Parameters.Add(new NpgsqlParameter("lease", NpgsqlTypes.NpgsqlDbType.Interval)
					{
						Value = leaseSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : DBNull.Value,
					});

					PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

					Assert.Equal("22023", refused.SqlState);
					Assert.Contains("p_lease_duration", refused.MessageText, StringComparison.Ordinal);
				}
			}
		}
	}

	private PostgreSqlWorkflowStore NewStore(string hub, int maxMessagesPerClaim)
		=> new(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions
			{
				HubName = hub,
				EnableListenNotify = false,
				MaxMessagesPerClaim = maxMessagesPerClaim,
			}),
			NullLogger<PostgreSqlWorkflowStore>.Instance);

	private static string Signal(int index) => $$"""{"eventType":"EventRaised","index":{{index}}}""";

	private static WorkflowOutboundMessage BootstrappedSignal(string instanceId, int index) => new()
	{
		TargetInstanceId = instanceId,
		Payload = Signal(index),

		// Exactly what WorkflowStoreBinding.BuildBootstrap attaches to every entity-addressed message: a fresh
		// execution id, because the sender cannot know whether the target already exists.
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "counter",
			Version = string.Empty,
		},
	};

	private static async Task SeedInstanceAsync(IWorkflowStore spi, string instanceId, CancellationToken cancellationToken)
		=> await spi.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "EntityHost",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, cancellationToken).ConfigureAwait(false);

	private static async Task SendSignalsAsync(IWorkflowStore spi, string instanceId, int count, CancellationToken cancellationToken)
		=> await spi.SendMessagesAsync(
			[.. Enumerable.Range(0, count).Select(index => new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = Signal(index) })],
			cancellationToken).ConfigureAwait(false);

	/// <summary>Commits a claimed batch, consuming exactly the messages it delivered and nothing else.</summary>
	/// <remarks>
	/// The minimum a checkpoint can be: no new history, no outbound messages, no rotation. That is enough,
	/// because consuming <see cref="WorkflowClaim.Messages"/> is what advances the drain — everything else a real
	/// batch writes is irrelevant to the bound under test.
	/// </remarks>
	private static async Task CheckpointConsumingAsync(IWorkflowStore spi, string instanceId, WorkflowClaim claim, CancellationToken cancellationToken)
		=> await spi.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = claim.ExecutionId },
				Name = "EntityHost",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
			},
		}, cancellationToken).ConfigureAwait(false);

	private async Task<long> CountExecutionsAsync(string hub, string instanceId, CancellationToken cancellationToken)
		=> await ScalarAsync(
			"SELECT COUNT(*) FROM WORKFLOW.EXECUTIONS WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
			hub,
			instanceId,
			cancellationToken).ConfigureAwait(false);

	private async Task<long> CountMessagesAsync(string hub, string instanceId, CancellationToken cancellationToken)
		=> await ScalarAsync(
			"SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @HUB AND TARGET_INSTANCE_ID = @INSTANCE_ID",
			hub,
			instanceId,
			cancellationToken).ConfigureAwait(false);

	private async Task<string?> NameOfAsync(string hub, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT E.NAME FROM WORKFLOW.EXECUTIONS E WHERE E.HUB = @HUB AND E.INSTANCE_ID = @INSTANCE_ID LIMIT 1",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hub);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				return (string?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task<long> ScalarAsync(string sql, string hub, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hub);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
			}
		}
	}
}
