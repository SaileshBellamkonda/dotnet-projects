// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Threading.Channels;

using GoldBull.Workflow.Internal;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the loop of the scheduler and its registration: it claims and completes until nothing is due, waits for the poll interval, records a schedule it cannot evaluate, outlives a failed store call
/// and refuses a store without schedules.
/// </summary>
/// <remarks>
/// No test sleeps. The wait between two looks runs on a clock that the test moves, and the store says when it was asked for a claim.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowSchedulerHostedServiceTests
{
	// How long a test waits for something that happens at once, before it gives up.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(5);

	private static readonly DateTime _now = new(2026, 3, 10, 12, 0, 5, DateTimeKind.Utc);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task StartAsync_OverAStoreWithoutSchedules_Fails()
	{
		using WorkflowSchedulerHostedService service = new(new ScriptedWorkflowStore(), new WorkflowSchedulerOptions(), new SteppedTimeProvider(), new RecordingLogger());

		WorkflowStoreConfigurationException refused = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => service.StartAsync(Ct));

		Assert.Contains(nameof(IWorkflowScheduleStore), refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARun_CompletesEveryDueScheduleBeforeItWaits()
	{
		ScriptedScheduleStore store = new(Claim("first"), Claim("second"), Claim("third"));
		SteppedTimeProvider time = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time);
		await time.WaitForDelayAsync();

		Assert.Equal(["first", "second", "third"], store.Rounds.Select(static round => round.ScheduleId));
		Assert.All(store.Rounds, round => Assert.Single(round.Starts));
		Assert.Equal("token-first", store.Rounds.First().LockToken);
		Assert.Equal(4, store.ClaimCount);
	}

	[Fact]
	public async Task ARun_LooksAgainWhenThePollIntervalHasPassed()
	{
		ScriptedScheduleStore store = new();
		SteppedTimeProvider time = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time, new WorkflowSchedulerOptions { PollInterval = TimeSpan.FromSeconds(7) });
		await time.WaitForDelayAsync();
		Assert.Equal(1, store.ClaimCount);

		time.Advance(TimeSpan.FromSeconds(6));
		Assert.Equal(1, store.ClaimCount);

		time.Advance(TimeSpan.FromSeconds(1));
		await time.WaitForDelayAsync();
		Assert.Equal(2, store.ClaimCount);
	}

	[Fact]
	public async Task ARun_ClaimsForTheLeaseAndStartsNoMoreThanARoundMay()
	{
		WorkflowScheduleClaim late = Claim("late") with { Now = _now.AddHours(1) };
		ScriptedScheduleStore store = new(late with { Schedule = late.Schedule with { Definition = late.Schedule.Definition with { Overlap = WorkflowScheduleOverlapPolicy.AllowAll } } });
		SteppedTimeProvider time = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time, new WorkflowSchedulerOptions { LeaseDuration = TimeSpan.FromMinutes(2), MaxStartsPerRound = 2 });
		await time.WaitForDelayAsync();

		Assert.Equal(TimeSpan.FromMinutes(2), store.LeaseDuration);
		Assert.Equal(2, Assert.Single(store.Rounds).Starts.Count);
	}

	// The zone is not known on this host: the round keeps where the schedule stands, says why and asks to be looked at in five minutes.
	[Fact]
	public async Task ARun_AScheduleThatCannotBeEvaluated_RecordsTheErrorAndGoesOnWithTheOthers()
	{
		WorkflowScheduleClaim broken = Claim("broken");
		broken = broken with
		{
			Schedule = broken.Schedule with
			{
				Definition = broken.Schedule.Definition with { TimeZoneId = "Nowhere/Town", Overlap = WorkflowScheduleOverlapPolicy.BufferOne },
				LastDueAt = _now.AddHours(-1),
				BufferedDueAt = _now.AddHours(-1),
			},
		};
		ScriptedScheduleStore store = new(broken, Claim("sound"));
		SteppedTimeProvider time = new();
		RecordingLogger logger = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time, logger: logger);
		await time.WaitForDelayAsync();

		WorkflowScheduleRound failed = store.Rounds.First();
		Assert.Equal("broken", failed.ScheduleId);
		Assert.Equal("token-broken", failed.LockToken);
		Assert.Empty(failed.Starts);
		Assert.Empty(failed.Terminations);
		Assert.Equal(broken.Schedule.NextDueAt, failed.NextDueAt);
		Assert.Equal(broken.Schedule.LastDueAt, failed.LastDueAt);
		Assert.Equal(broken.Schedule.BufferedDueAt, failed.BufferedDueAt);
		Assert.Equal(_now.AddMinutes(5), failed.NextActionAt);
		Assert.Contains("Nowhere/Town", failed.LastError, StringComparison.Ordinal);
		Assert.Equal(0, failed.MissedIncrement + failed.SkippedIncrement);
		Assert.Equal("sound", store.Rounds.Last().ScheduleId);
		Assert.Null(store.Rounds.Last().LastError);
		Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("broken", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ARun_AFailedStoreCall_IsLoggedAndTriedAgainAtTheNextLook(bool theClaimFails)
	{
		ScriptedScheduleStore store = new(Claim("first"), Claim("second"));
		InvalidOperationException failure = new("the database is away");
		if (theClaimFails)
		{
			store.ClaimFailure = failure;
		}
		else
		{
			store.CompletionFailure = failure;
		}

		SteppedTimeProvider time = new();
		RecordingLogger logger = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time, logger: logger);
		await time.WaitForDelayAsync();

		// The first look ends at the failure.
		Assert.Equal(1, store.ClaimCount);
		Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Exception == failure);

		time.Advance(TimeSpan.FromSeconds(5));
		await time.WaitForDelayAsync();

		Assert.Equal("second", store.Rounds.Last().ScheduleId);
	}

	// The store gives the round up when the schedule changed meanwhile. That is no failure.
	[Fact]
	public async Task ARun_ALostLease_GoesOnWithTheNextSchedule()
	{
		ScriptedScheduleStore store = new(Claim("first"), Claim("second")) { LeaseHolds = false };
		SteppedTimeProvider time = new();

		using WorkflowSchedulerHostedService service = await StartAsync(store, time);
		await time.WaitForDelayAsync();

		Assert.Equal(2, store.Rounds.Count);
	}

	[Fact]
	public async Task StopAsync_DuringAStoreCall_CancelsItAndEnds()
	{
		ScriptedScheduleStore store = new() { ClaimHangs = true };
		RecordingLogger logger = new();
		using WorkflowSchedulerHostedService service = new(store, new WorkflowSchedulerOptions(), new SteppedTimeProvider(), logger);
		await service.StartAsync(Ct);
		await store.WaitForClaimAsync();

		await service.StopAsync(Ct).WaitAsync(_patience, Ct);

		Assert.True(service.ExecuteTask?.IsCompletedSuccessfully);
		Assert.Empty(logger.Entries);
	}

	[Fact]
	public void Options_HaveTheDocumentedDefaults()
	{
		WorkflowSchedulerOptions options = new();

		Assert.Equal((TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), 10), (options.PollInterval, options.LeaseDuration, options.MaxStartsPerRound));
	}

	[Fact]
	public void AddWorkflowScheduler_CalledTwiceForAStore_RegistersOneSchedulerPerStore()
	{
		ServiceCollection services = new();

		_ = services.AddWorkflowScheduler().AddWorkflowScheduler();
		Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHostedService));

		_ = services.AddWorkflowScheduler(serviceKey: "orders").AddWorkflowScheduler(serviceKey: "billing").AddWorkflowScheduler(serviceKey: "orders");
		Assert.Equal(3, services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService)));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("orders")]
	public async Task AddWorkflowScheduler_RunsTheStoreOfItsKeyWithTheConfiguredOptions(string? serviceKey)
	{
		ScriptedScheduleStore store = new(Claim("first"));
		SteppedTimeProvider time = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time).AddKeyedSingleton<IWorkflowStore>(serviceKey, store);
		_ = services.AddWorkflowScheduler(options => options.LeaseDuration = TimeSpan.FromMinutes(3), serviceKey);
		await using ServiceProvider provider = services.BuildServiceProvider();
		IHostedService scheduler = Assert.Single(provider.GetServices<IHostedService>());

		await scheduler.StartAsync(Ct);
		await time.WaitForDelayAsync();
		await scheduler.StopAsync(Ct);

		Assert.Single(store.Rounds);
		Assert.Equal(TimeSpan.FromMinutes(3), store.LeaseDuration);
	}

	public static TheoryData<string> BadOptions { get; } = ["no poll interval", "a poll interval longer than a timer", "no lease", "no start per round"];

	[Theory]
	[MemberData(nameof(BadOptions))]
	public void AddWorkflowScheduler_WithAnOptionThatWouldBreakTheLoop_Throws(string bad)
	{
		Action<WorkflowSchedulerOptions> configure = bad switch
		{
			"no poll interval" => static options => options.PollInterval = TimeSpan.Zero,
			"a poll interval longer than a timer" => static options => options.PollInterval = TimeSpan.FromDays(60),
			"no lease" => static options => options.LeaseDuration = TimeSpan.Zero,
			_ => static options => options.MaxStartsPerRound = 0,
		};

		Assert.Throws<ArgumentOutOfRangeException>(nameof(configure), () => new ServiceCollection().AddWorkflowScheduler(configure));
	}

	// Due at 12:00 by a schedule that runs every ten minutes, claimed five seconds later.
	internal static WorkflowScheduleClaim Claim(string id) => new()
	{
		LockToken = "token-" + id,
		Now = _now,
		RunningInstanceIds = [],
		Schedule = new WorkflowSchedule
		{
			Definition = new WorkflowScheduleDefinition { Id = id, WorkflowName = "Report", Cron = "*/10 * * * *" },
			Revision = 1,
			NextDueAt = _now.AddSeconds(-5),
			CreatedAt = _now.AddDays(-1),
			UpdatedAt = _now.AddDays(-1),
		},
	};

	// Disposing the service cancels its loop, which ends it at the end of a test.
	internal static async Task<WorkflowSchedulerHostedService> StartAsync(IWorkflowStore store, TimeProvider time, WorkflowSchedulerOptions? options = null, ILogger? logger = null)
	{
		WorkflowSchedulerHostedService service = new(store, options ?? new WorkflowSchedulerOptions(), time, logger ?? new RecordingLogger());
		await service.StartAsync(Ct).ConfigureAwait(false);
		return service;
	}

	/// <summary>A clock whose timers fire only when the test moves it, and which says when a delay has begun.</summary>
	internal sealed class SteppedTimeProvider : TimeProvider
	{
		private readonly Lock _gate = new();
		private readonly List<SteppedTimer> _timers = [];
		private readonly Channel<bool> _armed = Channel.CreateUnbounded<bool>();
		private TimeSpan _elapsed;

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			SteppedTimer timer = new(this, () => callback(state));
			lock (_gate)
			{
				timer.Due = _elapsed + dueTime;
				_timers.Add(timer);
			}

			_ = _armed.Writer.TryWrite(true);
			return timer;
		}

		public async Task WaitForDelayAsync() => _ = await _armed.Reader.ReadAsync(Ct).AsTask().WaitAsync(_patience, Ct).ConfigureAwait(false);

		public void Advance(TimeSpan by)
		{
			SteppedTimer[] due;
			lock (_gate)
			{
				_elapsed += by;
				due = [.. _timers.Where(timer => timer.Due <= _elapsed)];
				_ = _timers.RemoveAll(timer => timer.Due <= _elapsed);
			}

			foreach (SteppedTimer timer in due)
			{
				timer.Fire();
			}
		}

		private sealed class SteppedTimer(SteppedTimeProvider clock, Action fire) : ITimer
		{
			public TimeSpan Due { get; set; }

			public void Fire() => fire();

			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
				lock (clock._gate)
				{
					_ = clock._timers.Remove(this);
				}
			}

			public ValueTask DisposeAsync()
			{
				Dispose();
				return ValueTask.CompletedTask;
			}
		}
	}

	/// <summary>A store that hands out the claims it was given, one at a time, and keeps the rounds they are completed with.</summary>
	internal sealed class ScriptedScheduleStore(params WorkflowScheduleClaim[] claims) : ScriptedWorkflowStore, IWorkflowScheduleStore
	{
		private readonly ConcurrentQueue<WorkflowScheduleClaim> _claims = new(claims);
		private readonly Channel<bool> _claimed = Channel.CreateUnbounded<bool>();
		private int _claimCount;

		public ConcurrentQueue<WorkflowScheduleRound> Rounds { get; } = new();

		public int ClaimCount => Volatile.Read(ref _claimCount);

		public TimeSpan LeaseDuration { get; private set; }

		/// <summary>Gets or sets what the next claim throws, once.</summary>
		public Exception? ClaimFailure { get; set; }

		/// <summary>Gets or sets what the next completion throws, once.</summary>
		public Exception? CompletionFailure { get; set; }

		public bool ClaimHangs { get; init; }

		public bool LeaseHolds { get; init; } = true;

		public async Task WaitForClaimAsync() => _ = await _claimed.Reader.ReadAsync(Ct).AsTask().WaitAsync(_patience, Ct).ConfigureAwait(false);

		public async Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
		{
			LeaseDuration = leaseDuration;
			_ = Interlocked.Increment(ref _claimCount);
			_ = _claimed.Writer.TryWrite(true);
			if (ClaimHangs)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			if (ClaimFailure is { } failure)
			{
				ClaimFailure = null;
				_ = _claims.TryDequeue(out _);
				throw failure;
			}

			return _claims.TryDequeue(out WorkflowScheduleClaim? claim) ? claim : null;
		}

		/// <summary>Gets or sets what becomes of a start.</summary>
		public WorkflowScheduleStartStatus Outcome { get; init; } = WorkflowScheduleStartStatus.Created;

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
		{
			if (CompletionFailure is { } failure)
			{
				CompletionFailure = null;
				throw failure;
			}

			Rounds.Enqueue(round);
			return Task.FromResult<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?>(
				LeaseHolds ? round.Starts.ToDictionary(static start => start.InstanceId, _ => Outcome, StringComparer.Ordinal) : null);
		}

		public Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}

	internal sealed class RecordingLogger : ILogger
	{
		public ConcurrentQueue<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			Entries.Enqueue((logLevel, formatter(state, exception), exception));
		}
	}
}
