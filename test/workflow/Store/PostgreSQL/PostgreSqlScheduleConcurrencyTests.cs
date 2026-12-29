// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs schedule rounds beside each other and beside the calls that create and address the same instances: each due time
/// gets one instance, and no call ends in a deadlock or any other failure.
/// </summary>
/// <remarks>
/// The interleaving differs from run to run, so a passing run shows that no failure occurred, not that none can. Every
/// list of targets is shuffled, so that the callers would meet the same rows in different orders if a routine locked them
/// in the order it was given.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness",
	Justification = "The order of test calls is not a security matter.")]
public sealed class PostgreSqlScheduleConcurrencyTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string WORKFLOW_NAME = "ScheduleConcurrencyWorkflow";
	private const string VERSION = "1.0";
	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";
	private const string EVENT_PAYLOAD = """{"eventType":"EventRaised","probe":"schedule-concurrency"}""";
	private const string TERMINATE_PAYLOAD = """{"eventType":"ExecutionTerminated"}""";

	private const int MAX_POOL_SIZE = 30;
	private const int SCHEDULERS = 8;
	private const int TIMEOUT_SECONDS = 120;

	private static readonly DateTime _firstDue = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private NpgsqlDataSource? _dataSource;
	private PostgreSqlWorkflowStore? _store;
	private string _hub = string.Empty;

	private IWorkflowScheduleStore Schedules => _store!;

	private IWorkflowStore Store => _store!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		NpgsqlConnectionStringBuilder builder = new(fixture.ConnectionString)
		{
			IncludeErrorDetail = true,
			MaxPoolSize = MAX_POOL_SIZE,
		};

		_dataSource = new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
		_hub = $"schedules-{Guid.NewGuid():N}";
		_store = new PostgreSqlWorkflowStore(
			_dataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = _hub, EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_store is not null)
		{
			await _store.DeleteAsync().ConfigureAwait(false);
			await _store.DisposeAsync().ConfigureAwait(false);
		}

		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ParallelSchedulersCreatesAndSends_StartEachDueTimeOnce()
	{
		const int SCHEDULES = 12;
		const int DUE_TIMES = 6;
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(TIMEOUT_SECONDS));
		CancellationToken ct = limit.Token;

		string[] scheduleIds = [.. Enumerable.Range(0, SCHEDULES).Select(static index => $"schedule-{index:D2}")];
		foreach (string scheduleId in scheduleIds)
		{
			await CreateScheduleAsync(scheduleId, ct).ConfigureAwait(true);
		}

		(string ScheduleId, DateTime Due)[] dueTimes =
			[.. scheduleIds.SelectMany(static id => Enumerable.Range(0, DUE_TIMES).Select(minute => (id, _firstDue.AddMinutes(minute))))];
		ConcurrentBag<(string ScheduleId, DateTime Due)> applied = [];
		ConcurrentBag<string> created = [];
		int claims = 0;

		// Every seventh claim is dropped, as by a scheduler that stops mid-round; its schedule is taken over after the lease.
		async Task ScheduleAsync()
		{
			while (applied.Count < dueTimes.Length)
			{
				WorkflowScheduleClaim? claim = await Schedules.TryClaimDueScheduleAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
				if (claim is null)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(20), ct).ConfigureAwait(false);
					continue;
				}

				if (Interlocked.Increment(ref claims) % 7 == 0)
				{
					continue;
				}

				string scheduleId = claim.Schedule.Definition.Id;
				DateTime due = claim.Schedule.NextDueAt!.Value;
				DateTime next = due.AddMinutes(1);
				CreateWorkflowRequest start = BuildStart(scheduleId, due);
				IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? outcome = await Schedules.CompleteScheduleRoundAsync(
					BuildRound(claim, next < _firstDue.AddMinutes(DUE_TIMES) ? next : null) with { Starts = [start] }, ct).ConfigureAwait(false);

				if (outcome is null)
				{
					continue;
				}

				applied.Add((scheduleId, due));
				Assert.NotEqual(WorkflowScheduleStartStatus.TakenByAnother, outcome[start.InstanceId]);
				if (outcome[start.InstanceId] == WorkflowScheduleStartStatus.Created)
				{
					created.Add(start.InstanceId);
				}
			}
		}

		// A client that creates, starts and addresses the instances the rounds are about to start.
		async Task ClientAsync()
		{
			(string ScheduleId, DateTime Due)[] order = [.. dueTimes];
			Random.Shared.Shuffle(order);
			foreach ((string scheduleId, DateTime due) in order)
			{
				CreateWorkflowRequest start = BuildStart(scheduleId, due);
				switch (Random.Shared.Next(3))
				{
					case 0:
						try
						{
							await Store.CreateWorkflowAsync(start, ct).ConfigureAwait(false);
							created.Add(start.InstanceId);
						}
						catch (WorkflowInstanceAlreadyExistsException)
						{
							// A round got there first.
						}

						break;

					case 1:
						IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? outcome = await Schedules.StartScheduledAsync(scheduleId, 1, [start], ct).ConfigureAwait(false);
						if (outcome![start.InstanceId] == WorkflowScheduleStartStatus.Created)
						{
							created.Add(start.InstanceId);
						}

						break;

					default:
						await Store.SendMessagesAsync([Event(start.InstanceId)], ct).ConfigureAwait(false);
						break;
				}
			}
		}

		await Task.WhenAll(
			[.. Enumerable.Range(0, SCHEDULERS).Select(_ => RunAsync(ScheduleAsync, limit)), .. Enumerable.Range(0, 4).Select(_ => RunAsync(ClientAsync, limit))]).ConfigureAwait(true);

		Assert.Equal(dueTimes.Order(), applied.Order());
		Assert.Equal(
			dueTimes.Select(static time => WorkflowScheduleInstanceId.ForDueTime(time.ScheduleId, time.Due)).Order(StringComparer.Ordinal),
			created.Order(StringComparer.Ordinal));
		Assert.Equal((long)dueTimes.Length, await CountAsync("SELECT count(*) FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.Equal((long)dueTimes.Length, await CountAsync("SELECT count(*) FROM workflow.executions WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.Equal(
			(long)dueTimes.Length,
			await CountAsync($"SELECT count(DISTINCT target_instance_id) FROM workflow.messages WHERE hub = @hub AND payload = '{START_PAYLOAD}'", ct).ConfigureAwait(true));
		Assert.Equal(
			(long)dueTimes.Length,
			await CountAsync($"SELECT count(*) FROM workflow.messages WHERE hub = @hub AND payload = '{START_PAYLOAD}'", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RoundsThatStartAndTerminate_WhileOthersSendToTheSameInstances_NeverDeadlock()
	{
		const int SCHEDULES = 8;
		const int ROUNDS = 12;
		const int RUNNING = 24;
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(TIMEOUT_SECONDS));
		CancellationToken ct = limit.Token;

		string[] scheduleIds = [.. Enumerable.Range(0, SCHEDULES).Select(static index => $"schedule-{index:D2}")];
		foreach (string scheduleId in scheduleIds)
		{
			await CreateScheduleAsync(scheduleId, ct).ConfigureAwait(true);
		}

		// The instances that run from the start, which every round may terminate and every send may address.
		CreateWorkflowRequest[] running = [.. Enumerable.Range(1, RUNNING).Select(static minute => BuildStart("schedule-00", _firstDue.AddMinutes(-minute)))];
		_ = await Schedules.StartScheduledAsync("schedule-00", 1, running, ct).ConfigureAwait(true);

		// Each round starts two instances: the one of its due time and one half a minute later.
		(string ScheduleId, DateTime Due)[] upcoming =
			[.. scheduleIds.SelectMany(static id => Enumerable.Range(0, ROUNDS * 2).Select(half => (id, _firstDue.AddSeconds(half * 30))))];
		string[] addressed =
			[.. running.Select(static start => start.InstanceId), .. upcoming.Select(static time => WorkflowScheduleInstanceId.ForDueTime(time.ScheduleId, time.Due))];
		int applied = 0;

		string[] Pick(string[] from, int count)
		{
			string[] copy = [.. from];
			Random.Shared.Shuffle(copy);
			return copy[..count];
		}

		async Task ScheduleAsync()
		{
			while (Volatile.Read(ref applied) < SCHEDULES * ROUNDS)
			{
				WorkflowScheduleClaim? claim = await Schedules.TryClaimDueScheduleAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
				if (claim is null)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(20), ct).ConfigureAwait(false);
					continue;
				}

				string scheduleId = claim.Schedule.Definition.Id;
				DateTime due = claim.Schedule.NextDueAt!.Value;
				DateTime next = due.AddMinutes(1);
				string[] terminated = Pick([.. running.Select(static start => start.InstanceId)], 10);
				WorkflowScheduleRound round = BuildRound(claim, next < _firstDue.AddMinutes(ROUNDS) ? next : null) with
				{
					Starts = [BuildStart(scheduleId, due), BuildStart(scheduleId, due.AddSeconds(30))],
					Terminations = [.. terminated.Select(static id => new WorkflowOutboundMessage { TargetInstanceId = id, Payload = TERMINATE_PAYLOAD })],
				};

				Assert.NotNull(await Schedules.CompleteScheduleRoundAsync(round, ct).ConfigureAwait(false));
				_ = Interlocked.Increment(ref applied);
			}
		}

		// Sends to the running instances and to the ones about to start; some of them start their target themselves.
		async Task SendAsync()
		{
			while (Volatile.Read(ref applied) < SCHEDULES * ROUNDS)
			{
				WorkflowOutboundMessage[] messages = [.. Pick(addressed, 8).Select(static (id, index) => index == 0 ? Starting(id) : Event(id))];
				await Store.SendMessagesAsync(messages, ct).ConfigureAwait(false);
			}
		}

		// Manual starts of due times that the rounds are working through, in another order.
		async Task BackfillAsync()
		{
			while (Volatile.Read(ref applied) < SCHEDULES * ROUNDS)
			{
				string scheduleId = scheduleIds[Random.Shared.Next(SCHEDULES)];
				CreateWorkflowRequest[] starts = [.. Enumerable.Range(0, 4).Select(_ => BuildStart(scheduleId, _firstDue.AddSeconds(Random.Shared.Next(ROUNDS * 2) * 30))).DistinctBy(static start => start.InstanceId)];
				_ = await Schedules.StartScheduledAsync(scheduleId, 1, starts, ct).ConfigureAwait(false);
			}
		}

		await Task.WhenAll(
			[
				.. Enumerable.Range(0, SCHEDULERS).Select(_ => RunAsync(ScheduleAsync, limit)),
				.. Enumerable.Range(0, 6).Select(_ => RunAsync(SendAsync, limit)),
				.. Enumerable.Range(0, 2).Select(_ => RunAsync(BackfillAsync, limit)),
			]).ConfigureAwait(true);

		Assert.Equal(
			(long)(RUNNING + upcoming.Length),
			await CountAsync("SELECT count(*) FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.True(await CountAsync($"SELECT count(*) FROM workflow.messages WHERE hub = @hub AND payload = '{TERMINATE_PAYLOAD}'", ct).ConfigureAwait(true) > 0);
	}

	// A change that is not committed yet holds the schedule's row. A call that names the revision from before it has to
	// wait for the change and then be refused; one that only read the row would see the old revision and act.
	[Theory]
	[InlineData("start")]
	[InlineData("delete")]
	[InlineData("pause")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallAtTheRevisionBeforeAnUncommittedChange_WaitsForIt_AndIsRefused(string operation)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(TIMEOUT_SECONDS));
		CancellationToken ct = limit.Token;
		_ = await CreateScheduleAsync("schedule-00", ct).ConfigureAwait(true);
		CreateWorkflowRequest start = BuildStart("schedule-00", _firstDue);

		Task call;
		NpgsqlConnection holder = await _dataSource!.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (holder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand change = new("CALL workflow.sp_set_schedule_paused(@hub, 'schedule-00', TRUE, NULL, NULL, 'holder')", holder, transaction);
				await using (change.ConfigureAwait(true))
				{
					change.Parameters.AddWithValue("hub", _hub);
					_ = await change.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				call = Task.Run(
					() => operation switch
					{
						"start" => Schedules.StartScheduledAsync("schedule-00", 1, [start], ct),
						"delete" => Schedules.DeleteScheduleAsync("schedule-00", 1, ct),
						_ => Schedules.SetSchedulePausedAsync("schedule-00", true, null, 1, "late", ct),
					},
					ct);
				while (!call.IsCompleted
					&& await CountAsync($"SELECT count(*) FROM pg_stat_activity WHERE {holder.ProcessID} = ANY(pg_blocking_pids(pid)) AND @hub <> ''", ct).ConfigureAwait(true) == 0)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(20), ct).ConfigureAwait(true);
				}

				await transaction.CommitAsync(ct).ConfigureAwait(true);
			}
		}

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(() => call).ConfigureAwait(true);
		Assert.NotNull(await Schedules.GetScheduleAsync("schedule-00", ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountAsync("SELECT count(*) FROM workflow.instances WHERE hub = @hub", ct).ConfigureAwait(true));
	}

	// The create reads what the delete noted only once the delete has committed, so it cannot miss the deleted revision.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACreateDuringAnUncommittedDelete_WaitsForIt_AndStartsAboveTheDeletedRevision()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(TIMEOUT_SECONDS));
		CancellationToken ct = limit.Token;
		_ = await CreateScheduleAsync("schedule-00", ct).ConfigureAwait(true);

		Task<WorkflowSchedule> create;
		NpgsqlConnection holder = await _dataSource!.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (holder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand delete = new("CALL workflow.sp_delete_schedule(@hub, 'schedule-00', NULL, NULL)", holder, transaction);
				await using (delete.ConfigureAwait(true))
				{
					delete.Parameters.AddWithValue("hub", _hub);
					_ = await delete.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				create = Task.Run(() => CreateScheduleAsync("schedule-00", ct), ct);
				while (!create.IsCompleted
					&& await CountAsync($"SELECT count(*) FROM pg_stat_activity WHERE {holder.ProcessID} = ANY(pg_blocking_pids(pid)) AND @hub <> ''", ct).ConfigureAwait(true) == 0)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(20), ct).ConfigureAwait(true);
				}

				await transaction.CommitAsync(ct).ConfigureAwait(true);
			}
		}

		Assert.Equal(2, (await create.ConfigureAwait(true)).Revision);
	}

	// A failing loop ends the others, which would otherwise wait for rounds that never come.
	private static Task RunAsync(Func<Task> loop, CancellationTokenSource limit)
		=> Task.Run(
			async () =>
			{
				try
				{
					await loop().ConfigureAwait(false);
				}
				catch
				{
					await limit.CancelAsync().ConfigureAwait(false);
					throw;
				}
			},
			limit.Token);

	private static CreateWorkflowRequest BuildStart(string scheduleId, DateTime due) => new()
	{
		InstanceId = WorkflowScheduleInstanceId.ForDueTime(scheduleId, due),
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = START_PAYLOAD,
		Tags = new Dictionary<string, string> { [WorkflowScheduleTags.SCHEDULE_ID] = scheduleId },
		DedupeStatuses = [],
	};

	private static WorkflowScheduleRound BuildRound(WorkflowScheduleClaim claim, DateTime? next) => new()
	{
		ScheduleId = claim.Schedule.Definition.Id,
		LockToken = claim.LockToken,
		NextDueAt = next,
		NextActionAt = next,
		LastDueAt = claim.Schedule.NextDueAt,
		BufferedDueAt = null,
		LastError = null,
	};

	private static WorkflowOutboundMessage Event(string instanceId) => new() { TargetInstanceId = instanceId, Payload = EVENT_PAYLOAD };

	private static WorkflowOutboundMessage Starting(string instanceId) => Event(instanceId) with
	{
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = WORKFLOW_NAME,
			Version = VERSION,
		},
	};

	private Task<WorkflowSchedule> CreateScheduleAsync(string scheduleId, CancellationToken cancellationToken)
		=> Schedules.CreateScheduleAsync(
			new WorkflowScheduleDefinition { Id = scheduleId, WorkflowName = WORKFLOW_NAME, Cron = "0 0 * * *" },
			_firstDue,
			"concurrency",
			cancellationToken);

	private async Task<long> CountAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = _dataSource!.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("hub", _hub);
			return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}
}
