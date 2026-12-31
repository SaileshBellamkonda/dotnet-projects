// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Threading.Channels;

using Doubles = GoldBull.Workflow.Engine.WorkflowSchedulerHostedServiceTests;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what a host declares about limits and fairness reaches the store when the worker starts, without replacing a
/// stored value, that the backstop asks the store to admit waiting steps at its interval, and that it reports the steps
/// of each limit from the usage it reads, without ever showing a key.
/// </summary>
/// <remarks>
/// The store is a double that only records the calls of <see cref="IWorkflowLimitStore"/> and keeps what was stored
/// first: it enforces no limit. The clock is a manual one, so a test fires the backstop instead of waiting for it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLimitDeclarationTests
{
	private const string HUB = "tenant-a";
	private const string WAITING = "workflow.engine.limit.step.waiting";
	private const string ADMITTED = "workflow.engine.limit.step.admitted";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task AWorker_WritesItsDeclarationsAtStartAsOnlyIfAbsent()
	{
		LimitStore store = new();
		ManualTimeProvider clock = new();
		await using ServiceProvider provider = BuildWorkerHost(store, clock, builder => builder
			.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 2 })
			.AddWorkflowFairness(
				new WorkflowFairnessSettings { Enabled = true, DefaultMaxRunning = 5 },
				new WorkflowFairnessKey { Key = "tenant-1", Weight = 3 }));

		await StartAsync(provider).ConfigureAwait(true);

		Assert.Equal(2, store.Limits["api"].MaxConcurrent);
		Assert.Equal(5, store.Settings?.DefaultMaxRunning);
		Assert.Equal(3, store.Keys["tenant-1"].Weight);
		Assert.Equal([true, true, true], store.OnlyIfAbsent);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public async Task ADeclaration_LeavesAStoredValueAsItIs()
	{
		LimitStore store = new();
		store.Limits["api"] = new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 9 };
		store.Settings = new WorkflowFairnessSettings { DefaultWeight = 7 };
		store.Keys["tenant-1"] = new WorkflowFairnessKey { Key = "tenant-1", Weight = 8 };
		await using ServiceProvider provider = BuildWorkerHost(store, new ManualTimeProvider(), builder => builder
			.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 2 })
			.AddWorkflowFairness(new WorkflowFairnessSettings { Enabled = true }, new WorkflowFairnessKey { Key = "tenant-1", Weight = 3 }));

		await StartAsync(provider).ConfigureAwait(true);

		Assert.Equal(9, store.Limits["api"].MaxConcurrent);
		Assert.Equal(7, store.Settings.DefaultWeight);
		Assert.Equal(8, store.Keys["tenant-1"].Weight);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheLastDeclarationOfAName_Stands()
	{
		LimitStore store = new();
		await using ServiceProvider provider = BuildWorkerHost(store, new ManualTimeProvider(), builder => builder
			.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 2 })
			.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 4 }));

		await StartAsync(provider).ConfigureAwait(true);

		Assert.Equal(4, store.Limits["api"].MaxConcurrent);
		Assert.Single(store.OnlyIfAbsent);
		Assert.Null(store.Settings);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public void AnInvalidDeclaration_IsRefusedWhereItIsMade()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		_ = Assert.ThrowsAny<ArgumentException>(() => builder.AddWorkflowLimit(new WorkflowLimitDefinition { Name = " " }));
		_ = Assert.ThrowsAny<ArgumentException>(() => builder.AddWorkflowFairness(new WorkflowFairnessSettings { DefaultWeight = 0 }));
		_ = Assert.ThrowsAny<ArgumentException>(
			() => builder.AddWorkflowFairness(new WorkflowFairnessSettings(), new WorkflowFairnessKey { Key = "tenant-1", Weight = 0 }));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AStoreWithoutLimits_FailsTheStartOfAWorkerThatDeclaresSome(bool limit)
	{
		ManualTimeProvider clock = new();
		await using ServiceProvider provider = BuildWorkerHost(new HostedStore(), clock, builder => _ = limit
			? builder.AddWorkflowLimit(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 2 })
			: builder.AddWorkflowFairness(new WorkflowFairnessSettings { Enabled = true }));

		WorkflowStoreConfigurationException failure = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => StartAsync(provider)).ConfigureAwait(true);

		Assert.Contains(nameof(IWorkflowLimitStore), failure.Message, StringComparison.Ordinal);
		Assert.Empty(clock.BackstopTimers);
	}

	[Fact]
	public async Task AStoreWithoutLimits_RunsNoBackstop()
	{
		ManualTimeProvider clock = new();
		await using ServiceProvider provider = BuildWorkerHost(new HostedStore(), clock, configure: null);

		await StartAsync(provider).ConfigureAwait(true);

		Assert.Empty(clock.BackstopTimers);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public async Task AWorker_AsksTheStoreToAdmitWaitingStepsAtEveryTick_UntilItStops()
	{
		LimitStore store = new();
		ManualTimeProvider clock = new();
		await using ServiceProvider provider = BuildWorkerHost(store, clock, configure: null);

		await StartAsync(provider).ConfigureAwait(true);

		ManualTimer timer = Assert.Single(clock.BackstopTimers);
		Assert.Equal(0, store.Admissions);

		timer.Fire();
		await store.WaitForAdmissionsAsync(1, TestContext.Current.CancellationToken).ConfigureAwait(true);
		timer.Fire();
		await store.WaitForAdmissionsAsync(2, TestContext.Current.CancellationToken).ConfigureAwait(true);

		await StopAsync(provider).ConfigureAwait(true);

		Assert.True(timer.IsDisposed);
	}

	[Fact]
	public async Task AFailedPass_DoesNotEndTheBackstop()
	{
		LimitStore store = new() { FailFirstAdmission = true };
		ManualTimeProvider clock = new();
		await using ServiceProvider provider = BuildWorkerHost(store, clock, configure: null);
		await StartAsync(provider).ConfigureAwait(true);
		ManualTimer timer = Assert.Single(clock.BackstopTimers);

		timer.Fire();
		await store.WaitForAdmissionsAsync(1, TestContext.Current.CancellationToken).ConfigureAwait(true);
		timer.Fire();
		await store.WaitForAdmissionsAsync(2, TestContext.Current.CancellationToken).ConfigureAwait(true);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(HUB)]
	public async Task TheBackstop_RunsOnAHostWithoutAWorker_OncePerStore(string? serviceKey)
	{
		// The host of the store API: its workers are remote and cannot admit anything themselves.
		LimitStore store = new();
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddKeyedSingleton<IWorkflowStore>(serviceKey, store);
		services.AddWorkflowLimitBackstop(serviceKey);
		services.AddWorkflowLimitBackstop(serviceKey);
		await using ServiceProvider provider = services.BuildServiceProvider();

		await StartAsync(provider).ConfigureAwait(true);
		Assert.Single(clock.BackstopTimers).Fire();
		await store.WaitForAdmissionsAsync(1, TestContext.Current.CancellationToken).ConfigureAwait(true);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheBackstopOfAStoreWithoutLimits_StartsAndDoesNothing()
	{
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddSingleton<IWorkflowStore>(new HostedStore());
		services.AddWorkflowLimitBackstop();
		await using ServiceProvider provider = services.BuildServiceProvider();

		await StartAsync(provider).ConfigureAwait(true);

		Assert.Empty(clock.BackstopTimers);

		await StopAsync(provider).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheBackstop_ReportsWaitingAndAdmittedStepsByLimitAndHub_UntilItStops()
	{
		LimitStore store = new() { Usage = _usage };
		ManualTimeProvider clock = new();
		using Meter meter = new("GoldBull.Workflow.Tests.Limits");
		using WorkflowLimitBackstopHostedService backstop = new(store, clock, new Doubles.RecordingLogger()) { Meter = meter };
		await backstop.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await RunPassesAsync(store, clock, 2).ConfigureAwait(true);

		// The two keys of "api" are summed: a key is never a tag.
		Assert.Equal(
			[
				$"{ADMITTED} 0 workflow.hub.name=scripted-hub;workflow.limit.defined=False;workflow.limit.name=ghost",
				$"{ADMITTED} 3 workflow.hub.name=scripted-hub;workflow.limit.defined=True;workflow.limit.name=api",
				$"{WAITING} 3 workflow.hub.name=scripted-hub;workflow.limit.defined=False;workflow.limit.name=ghost",
				$"{WAITING} 4 workflow.hub.name=scripted-hub;workflow.limit.defined=True;workflow.limit.name=api",
			],
			Observe(meter));

		await backstop.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(Observe(meter));
	}

	[Fact]
	public async Task AnUndefinedName_IsWarnedOnce_WithoutItsKeys()
	{
		LimitStore store = new()
		{
			Usage =
			[
				.. _usage,
				new WorkflowLimitUsage { Name = "ghost", Key = "secret-c", IsDefined = false, Waiting = 1 },
			],
		};
		ManualTimeProvider clock = new();
		Doubles.RecordingLogger logger = new();
		using WorkflowLimitBackstopHostedService backstop = new(store, clock, logger);
		await backstop.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await RunPassesAsync(store, clock, 3).ConfigureAwait(true);
		await backstop.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		(LogLevel level, string message, _) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("ghost", message, StringComparison.Ordinal);
		Assert.Contains("scripted-hub", message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AFailedUsageRead_ReportsNothingAndDoesNotEndTheBackstop()
	{
		LimitStore store = new() { Usage = _usage };
		ManualTimeProvider clock = new();
		Doubles.RecordingLogger logger = new();
		using Meter meter = new("GoldBull.Workflow.Tests.Limits.Failing");
		using WorkflowLimitBackstopHostedService backstop = new(store, clock, logger) { Meter = meter };
		await backstop.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await RunPassesAsync(store, clock, 2).ConfigureAwait(true);
		store.FailUsage = true;
		await RunPassesAsync(store, clock, 2).ConfigureAwait(true);

		Assert.Empty(Observe(meter));
		Assert.Contains(logger.Entries, static entry => entry.Exception is WorkflowStoreException);

		await backstop.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	// Two keys of a defined limit, and a name the hub does not define.
	private static readonly WorkflowLimitUsage[] _usage =
	[
		new() { Name = "api", Key = "secret-a", IsDefined = true, Running = 2, Waiting = 1 },
		new() { Name = "api", Key = "secret-b", IsDefined = true, Running = 1, Waiting = 3 },
		new() { Name = "ghost", IsDefined = false, Waiting = 3 },
	];

	// A pass is known to be over once the next one asked for an admission, so this runs `count` ticks, of which all but the
	// last are complete on return.
	private static async Task RunPassesAsync(LimitStore store, ManualTimeProvider clock, int count)
	{
		ManualTimer timer = Assert.Single(clock.BackstopTimers);
		for (int pass = 0; pass < count; pass++)
		{
			int next = store.Admissions + 1;
			timer.Fire();
			await store.WaitForAdmissionsAsync(next, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private static List<string> Observe(Meter meter)
	{
		List<string> measurements = [];
		using MeterListener listener = new()
		{
			// By instance: other tests publish meters of their own at the same time.
			InstrumentPublished = (instrument, publishing) =>
			{
				if (ReferenceEquals(instrument.Meter, meter))
				{
					publishing.EnableMeasurementEvents(instrument);
				}
			},
		};
		listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => measurements.Add(
			$"{instrument.Name} {value} {string.Join(';', tags.ToArray().Select(static tag => $"{tag.Key}={tag.Value}").Order(StringComparer.Ordinal))}"));
		listener.Start();
		listener.RecordObservableInstruments();
		measurements.Sort(StringComparer.Ordinal);
		return measurements;
	}

	private static ServiceProvider BuildWorkerHost(IWorkflowStore store, TimeProvider clock, Action<IWorkflowWorkerBuilder>? configure)
	{
		ServiceCollection services = new();
		services.AddSingleton(clock);
		services.AddSingleton(store);
		services.AddWorkflowWorker(configure);
		return services.BuildServiceProvider();
	}

	private static async Task StartAsync(ServiceProvider provider)
	{
		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task StopAsync(ServiceProvider provider)
	{
		foreach (IHostedService service in provider.GetServices<IHostedService>().Reverse())
		{
			await service.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	// Records the timers of the backstop, which are the ones that repeat at its interval, and fires none by itself.
	private sealed class ManualTimeProvider : TimeProvider
	{
		private readonly ConcurrentQueue<ManualTimer> _timers = new();

		public IReadOnlyList<ManualTimer> BackstopTimers
			=> [.. _timers.Where(static timer => timer.Period == WorkflowLimitConstants.BackstopInterval)];

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			ManualTimer timer = new(callback, state, period);
			_timers.Enqueue(timer);
			return timer;
		}
	}

	private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan period) : ITimer
	{
		public TimeSpan Period { get; } = period;

		public bool IsDisposed { get; private set; }

		public void Fire() => callback(state);

		public bool Change(TimeSpan dueTime, TimeSpan period) => !IsDisposed;

		public void Dispose() => IsDisposed = true;

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}

	// The scripted store refuses the lifecycle calls, which a worker host makes.
	private class HostedStore : ScriptedWorkflowStore, IWorkflowStore
	{
		public new Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

		public new Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

		public new Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => Task.CompletedTask;
	}

	private sealed class LimitStore : HostedStore, IWorkflowLimitStore
	{
		private readonly Channel<int> _admitted = Channel.CreateUnbounded<int>();
		private int _seen;
		private int _admissions;

		public Dictionary<string, WorkflowLimitDefinition> Limits { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, WorkflowFairnessKey> Keys { get; } = new(StringComparer.Ordinal);

		public WorkflowFairnessSettings? Settings { get; set; }

		public List<bool> OnlyIfAbsent { get; } = [];

		public bool FailFirstAdmission { get; init; }

		public IReadOnlyList<WorkflowLimitUsage> Usage { get; init; } = [];

		public bool FailUsage { get; set; }

		public int Admissions => Volatile.Read(ref _admissions);

		public async Task WaitForAdmissionsAsync(int count, CancellationToken cancellationToken)
		{
			while (_seen < count)
			{
				_seen = await _admitted.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
			}
		}

		public Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default)
		{
			int admission = Interlocked.Increment(ref _admissions);
			_ = _admitted.Writer.TryWrite(admission);
			return FailFirstAdmission && admission == 1
				? Task.FromException<int>(new WorkflowStoreException("The store is away."))
				: Task.FromResult(0);
		}

		public Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		{
			OnlyIfAbsent.Add(onlyIfAbsent);
			return Task.FromResult(Store(Limits, definition.Name, definition, onlyIfAbsent));
		}

		public Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		{
			OnlyIfAbsent.Add(onlyIfAbsent);
			if (onlyIfAbsent && Settings is not null)
			{
				return Task.FromResult(false);
			}

			Settings = settings;
			return Task.FromResult(true);
		}

		public Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		{
			OnlyIfAbsent.Add(onlyIfAbsent);
			return Task.FromResult(Store(Keys, configuration.Key, configuration, onlyIfAbsent));
		}

		public Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default)
			=> FailUsage
				? Task.FromException<IReadOnlyList<WorkflowLimitUsage>>(new WorkflowStoreException("The store is away."))
				: Task.FromResult(Usage);

		public Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		private static bool Store<T>(Dictionary<string, T> values, string name, T value, bool onlyIfAbsent)
		{
			if (onlyIfAbsent)
			{
				return values.TryAdd(name, value);
			}

			values[name] = value;
			return true;
		}
	}
}
