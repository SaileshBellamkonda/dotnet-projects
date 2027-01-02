// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLimitDeadlockTests
{
	/// <summary>Creates instances under a fixed set of ids, which replaces the finished ones and discards their steps.</summary>
	private Task CreateAsync(Hub hub, CancellationToken cancellationToken)
		=> RepeatAsync("create", () => !_isDraining, async () =>
		{
			IWorkflowStore engine = hub.Store;
			try
			{
				await engine.CreateWorkflowAsync(NewCreateRequest(RandomInstanceId()), cancellationToken).ConfigureAwait(false);
				Count("instance created or replaced");
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				Count("instance still running");
			}

			await Task.Delay(3, cancellationToken).ConfigureAwait(false);
		});

	/// <summary>
	/// Takes a turn of whichever instance is claimable and queues steps that share the limit keys and tenants. A turn that
	/// queues none ends the instance, and so does one told to terminate; the steps queued before stay.
	/// </summary>
	private Task TurnAsync(Hub hub, CancellationToken cancellationToken)
		=> RepeatAsync("turn", () => !_isFinished, async () =>
		{
			IWorkflowStore engine = hub.Store;
			WorkflowClaim? claim = await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			if (claim is null)
			{
				await Task.Delay(5, cancellationToken).ConfigureAwait(false);
				return;
			}

			bool isTerminated = claim.Messages.Any(static message => string.Equals(message.Payload, TERMINATE_PAYLOAD, StringComparison.Ordinal));
			int count = _isDraining || _backlogs.GetValueOrDefault(hub.Name) >= BACKLOG_BOUND ? 0 : Random.Shared.Next(1, 7);
			WorkflowStatus status = isTerminated ? WorkflowStatus.Terminated
				: count == 0 || Random.Shared.Next(100) < 25 ? WorkflowStatus.Completed
				: WorkflowStatus.Running;
			await CheckpointAsync(engine, claim, status, [.. Enumerable.Range(0, count).Select(_ => RandomStep(claim.InstanceId))], cancellationToken).ConfigureAwait(false);
			Count("turn checkpointed");
		});

	/// <summary>Claims steps and ends each claim one of the ways a worker can.</summary>
	/// <param name="hub">The hub of the claimer.</param>
	/// <param name="store">The store to claim through, whose lease length the claim takes.</param>
	/// <param name="canExpire">Whether the claimer may walk away, which only a short lease recovers from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	private Task ClaimStepsAsync(Hub hub, PostgreSqlWorkflowStore store, bool canExpire, CancellationToken cancellationToken)
		=> RepeatAsync("step", () => !_isFinished, async () =>
		{
			IWorkflowStore engine = store;
			StepClaim? claim = await engine.TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			if (claim is null)
			{
				await Task.Delay(5, cancellationToken).ConfigureAwait(false);
				return;
			}

			if (claim.DequeueCount > 1)
			{
				Count("step claimed again");
			}

			// The work, which keeps the place of the step taken for a while.
			await Task.Delay(Random.Shared.Next(1, 15), cancellationToken).ConfigureAwait(false);

			int choice = _isDraining ? 0 : Random.Shared.Next(100);
			switch (choice)
			{
				case >= 90 when canExpire:
					Count("step left to expire");
					break;
				case >= 80:
					await engine.AbandonStepAsync(claim.MessageId, claim.LockToken, cancellationToken).ConfigureAwait(false);
					Count("step abandoned");
					break;
				case >= 70:
					await engine.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromMilliseconds(Random.Shared.Next(10, 80)), cancellationToken).ConfigureAwait(false);
					Count("step abandoned with delay");
					break;
				case >= 60:
					_ = await engine.RenewStepLockAsync(claim.MessageId, claim.LockToken, cancellationToken).ConfigureAwait(false);
					Count("step renewed");
					await CompleteAsync(engine, claim, "completed", cancellationToken).ConfigureAwait(false);
					break;
				case >= 40:
					await CompleteAsync(engine, claim, "failed", cancellationToken).ConfigureAwait(false);
					break;
				default:
					await CompleteAsync(engine, claim, "completed", cancellationToken).ConfigureAwait(false);
					break;
			}
		});

	private async Task CompleteAsync(IWorkflowStore engine, StepClaim claim, string outcome, CancellationToken cancellationToken)
	{
		await engine.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = claim.MessageId,
				LockToken = claim.LockToken,
				Response = new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = outcome },
			},
			cancellationToken).ConfigureAwait(false);
		Count("step " + outcome);
	}

	/// <summary>The backstop of a dispatcher and the cleanup of keys that maintenance runs.</summary>
	private Task AdmitAsync(Hub hub, CancellationToken cancellationToken)
		=> RepeatAsync("backstop", () => !_isFinished, async () =>
		{
			IWorkflowLimitStore limits = hub.Store;
			Count("admitted by the backstop", await limits.AdmitWaitingStepsAsync(cancellationToken).ConfigureAwait(false));
			// The first call marks an unused key and a later one removes it.
			Count("unused keys removed", await CallForCountAsync("CALL workflow.sp_remove_unused_limit_keys(INTERVAL '0', 1000, NULL)", cancellationToken).ConfigureAwait(false));
			await Task.Delay(20, cancellationToken).ConfigureAwait(false);
		});

	/// <summary>
	/// Terminates instances and removes finished ones by id, by range, by partition and as headless rows. The last two
	/// span every hub.
	/// </summary>
	private Task TerminateAsync(Hub hub, CancellationToken cancellationToken)
		=> RepeatAsync("terminate", () => !_isDraining, async () =>
		{
			IWorkflowStore engine = hub.Store;
			IWorkflowStateStore states = hub.Store;
			WorkflowPurgeFilter filter = new()
			{
				CreatedTimeFrom = DateTime.UtcNow.AddDays(-1),
				RuntimeStatus = [WorkflowStatus.Completed, WorkflowStatus.Terminated],
				Limit = 3,
			};

			switch (Random.Shared.Next(8))
			{
				case 0:
					filter = filter with { InstanceIds = [RandomInstanceId(), RandomInstanceId(), RandomInstanceId()] };
					Count("purged by id", (await states.PurgeInstancesAsync(filter, cancellationToken).ConfigureAwait(false)).DeletedInstanceCount);
					break;
				case 1:
					Count("purged by range", (await states.PurgeInstancesAsync(filter, cancellationToken).ConfigureAwait(false)).DeletedInstanceCount);
					break;
				case 2:
					Count("purged by partition", await CallForCountAsync(
						"CALL workflow.sp_purge_partition_instances(CURRENT_TIMESTAMP - INTERVAL '1 day', CURRENT_TIMESTAMP + INTERVAL '1 day', 3, NULL, NULL)",
						cancellationToken).ConfigureAwait(false));
					break;
				case 3:
					await OrphanAsync(hub, cancellationToken).ConfigureAwait(false);
					Count("purged headless", await CallForCountAsync("CALL workflow.sp_delete_headless_instances(5, NULL, TRUE)", cancellationToken).ConfigureAwait(false));
					break;
				default:
					await engine.SendMessagesAsync(
						[new WorkflowOutboundMessage { TargetInstanceId = RandomInstanceId(), Payload = TERMINATE_PAYLOAD }],
						cancellationToken).ConfigureAwait(false);
					break;
			}

			await Task.Delay(5, cancellationToken).ConfigureAwait(false);
		});

	private async Task<int> CallForCountAsync(string sql, CancellationToken cancellationToken)
		=> (int)(await SqlStatements.ReadValueAsync(_dataSource, sql, cancellationToken).ConfigureAwait(false))!;

	/// <summary>Takes the executions of a finished instance away, as a partition drop does, under the instance lock.</summary>
	private Task OrphanAsync(Hub hub, CancellationToken cancellationToken)
		=> SqlStatements.ExecuteAsync(
			_dataSource,
			$"""
			WITH orphan AS (
				SELECT i.hub, i.instance_id FROM workflow.instances AS i
				WHERE i.hub = '{hub.Name}' AND i.run_status IN ('Completed', 'Terminated') AND i.visible_at IS NULL AND i.lock_token IS NULL
				LIMIT 2
				FOR UPDATE SKIP LOCKED
			)
			DELETE FROM workflow.executions AS e USING orphan AS o WHERE e.hub = o.hub AND e.instance_id = o.instance_id
			""",
			cancellationToken);

	/// <summary>Changes limits, caps and settings, none above the bound the sampler checks.</summary>
	private Task ChangeLimitsAsync(Hub hub, CancellationToken cancellationToken)
		=> RepeatAsync("change", () => !_isDraining, async () =>
		{
			IWorkflowLimitStore limits = hub.Store;
			Stopwatch clock = Stopwatch.StartNew();
			await ChangeOnceAsync(limits, cancellationToken).ConfigureAwait(false);
			Slowest(SLOWEST_CHANGE, clock);
			await Task.Delay(40, cancellationToken).ConfigureAwait(false);
		});

	private async Task ChangeOnceAsync(IWorkflowLimitStore limits, CancellationToken cancellationToken)
	{
		switch (Random.Shared.Next(5))
		{
			case 0:
				_ = await limits.SetLimitAsync(Changing(Random.Shared.Next(1, CHANGING_MAX + 1)), cancellationToken: cancellationToken).ConfigureAwait(false);
				Count("limit changed");
				break;
			case 1:
				_ = await limits.DeleteLimitAsync(CHANGING_LIMIT, cancellationToken).ConfigureAwait(false);
				await Task.Delay(20, cancellationToken).ConfigureAwait(false);
				_ = await limits.SetLimitAsync(Changing(CHANGING_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
				Count("limit deleted and defined");
				break;
			case 2:
				_ = await limits.SetLimitAsync(Rated(Random.Shared.Next(50, 300)), cancellationToken: cancellationToken).ConfigureAwait(false);
				Count("limit changed");
				break;
			case 3:
				_ = await limits.SetFairnessKeyAsync(
					new WorkflowFairnessKey { Key = CHANGING_TENANT, MaxRunning = Random.Shared.Next(1, CHANGING_TENANT_CAP + 1), Weight = Random.Shared.Next(1, 1001) },
					cancellationToken: cancellationToken).ConfigureAwait(false);
				Count("cap changed");
				break;
			default:
				_ = await limits.SetFairnessSettingsAsync(Settings(Random.Shared.Next(2) == 0), cancellationToken: cancellationToken).ConfigureAwait(false);
				Count("settings changed");
				break;
		}
	}

	/// <summary>
	/// Fills a hub of its own and deletes it while one of its steps completes, beside the purges that span every hub.
	/// </summary>
	private Task RecycleHubAsync(PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
		=> RepeatAsync("recycle", () => !_isDraining, async () =>
		{
			IWorkflowStore engine = store;
			IWorkflowLimitStore limits = store;
			await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
			_ = await limits.SetLimitAsync(new WorkflowLimitDefinition { Name = FIXED_LIMIT, MaxConcurrent = FIXED_MAX }, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = FIXED_TENANT, MaxRunning = FIXED_TENANT_CAP }, cancellationToken: cancellationToken).ConfigureAwait(false);

			string instanceId = "recycled-" + Guid.NewGuid().ToString("N");
			await engine.CreateWorkflowAsync(NewCreateRequest(instanceId), cancellationToken).ConfigureAwait(false);
			WorkflowClaim? claim = await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			if (claim is not null)
			{
				WorkflowStatus status = Random.Shared.Next(2) == 0 ? WorkflowStatus.Completed : WorkflowStatus.Running;
				await CheckpointAsync(engine, claim, status, [.. Enumerable.Range(0, 8).Select(_ => RandomStep(claim.InstanceId))], cancellationToken).ConfigureAwait(false);
			}

			StepClaim? step = await engine.TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			await Task.Delay(Random.Shared.Next(1, 40), cancellationToken).ConfigureAwait(false);

			Task completion = step is null ? Task.CompletedTask : IgnoreRemovedAsync(() => CompleteAsync(engine, step, "completed", cancellationToken));
			Stopwatch clock = Stopwatch.StartNew();
			Task deletion = store.DeleteAsync(cancellationToken);
			await deletion.ConfigureAwait(false);
			Slowest(SLOWEST_DELETION, clock);
			await completion.ConfigureAwait(false);
			Count("hub deleted");
		});

	/// <summary>Repeats one role until it is told to stop, recording every error it is not meant to meet.</summary>
	private async Task RepeatAsync(string role, Func<bool> isWanted, Func<Task> action)
	{
		await Task.Yield();
		while (isWanted())
		{
			try
			{
				await IgnoreRemovedAsync(action).ConfigureAwait(false);
			}
			catch (WorkflowStoreException exception)
			{
				_failures.Enqueue($"{role}: {Describe(exception)}");
			}
			catch (PostgresException exception)
			{
				_failures.Enqueue($"{role}: {Describe(exception)}");
			}
		}
	}

	/// <summary>Runs a call that may find its lease, step, instance or hub taken away by another role.</summary>
	private async Task IgnoreRemovedAsync(Func<Task> action)
	{
		try
		{
			await action().ConfigureAwait(false);
		}
		catch (LeaseLostException)
		{
			Count("lease lost");
		}
		catch (HubNotFoundException)
		{
			Count("hub gone");
		}
		catch (WorkflowStoreException exception) when (exception.Message.StartsWith("No step message", StringComparison.Ordinal)
			|| exception.Message.StartsWith("No workflow instance", StringComparison.Ordinal))
		{
			Count("step or instance gone");
		}
	}

	private static string Describe(Exception exception)
		=> (exception as PostgresException ?? exception.InnerException as PostgresException) is { } postgres
			? $"{postgres.SqlState} {postgres.MessageText} {postgres.Detail} {postgres.Where}"
			: exception.ToString();

	private static string RandomInstanceId() => "i" + Random.Shared.Next(INSTANCE_IDS).ToString(CultureInfo.InvariantCulture);

	/// <summary>A step under one of the limit keys or none, of a random level and tenant.</summary>
	private static WorkflowOutboundMessage RandomStep(string instanceId)
	{
		string? limit = Random.Shared.Next(4) switch
		{
			0 => FIXED_LIMIT,
			1 => CHANGING_LIMIT,
			2 => RATED_LIMIT,
			_ => null,
		};

		// A few keys are rare, so that their rows are removed as unused and inserted again.
		string limitKey = Random.Shared.Next(10) == 0
			? "rare" + Random.Shared.Next(20).ToString(CultureInfo.InvariantCulture)
			: _limitKeys[Random.Shared.Next(_limitKeys.Length)];
		string tenant = Random.Shared.Next(10) == 0
			? "rare" + Random.Shared.Next(50).ToString(CultureInfo.InvariantCulture)
			: _tenants[Random.Shared.Next(_tenants.Length)];

		return new WorkflowOutboundMessage
		{
			TargetInstanceId = instanceId,
			Payload = "step",
			Limit = limit is null ? null : new WorkflowStepLimit(limit, limitKey),
			Priority = (WorkflowStepPriority)Random.Shared.Next(1, 4),
			FairnessKey = tenant,
		};
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = "start",
		DedupeStatuses = [WorkflowStatus.Completed, WorkflowStatus.Terminated],
	};

	private static Task CheckpointAsync(
		IWorkflowStore engine,
		WorkflowClaim claim,
		WorkflowStatus status,
		IReadOnlyList<WorkflowOutboundMessage> steps,
		CancellationToken cancellationToken)
		=> engine.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = claim.InstanceId,
				ExecutionId = claim.ExecutionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(static message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = steps,
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
					Name = WORKFLOW_NAME,
					Version = VERSION,
					Status = status,
					CreatedTime = claim.ExecutionCreatedAt,
					LastUpdatedTime = DateTime.UtcNow,
					CompletedTime = status == WorkflowStatus.Running ? null : DateTime.UtcNow,
				},
			},
			cancellationToken);
}
