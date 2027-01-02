// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what a worker with catalogue sources publishes: the sources are read before the first registration and at each
/// heartbeat, a changed list registers the worker again and an unchanged one only heartbeats. A source that fails or
/// hangs keeps its last list, and what the registry cannot keep is reported once for each changed list.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowWorkerStepCatalogSourceTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	private const int ENTRIES_DROPPED_EVENT = 1308;

	private const int SOURCE_FAILED_EVENT = 1312;

	// Not an interval anything else in the worker waits for, so the clock can tell the heartbeat delay from the others.
	private static readonly TimeSpan _interval = TimeSpan.FromSeconds(37);

	[Fact]
	public async Task ChangedSource_RegistersAgain_AndAnUnchangedOneOnlyHeartbeats()
	{
		ListSource source = new(Step("Tools/a"));
		using Publishing publishing = await Publishing.StartAsync(source).ConfigureAwait(true);

		Assert.Equal(["Tools/a"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));

		source.Steps = [Step("Tools/a"), Step("Tools/b")];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal(["Tools/a", "Tools/b"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		// The same steps in another order are no change.
		source.Steps = [Step("Tools/b"), Step("Tools/a")];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));

		// A changed description is a change.
		source.Steps = [Step("Tools/a"), Step("Tools/b") with { Description = "Changed." }];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal(["Tools/a", "Tools/b"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		source.Steps = [];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Empty((await publishing.NextRegistrationAsync().ConfigureAwait(true)).Steps);
	}

	[Fact]
	public async Task RegisteredSteps_ComeBeforeThoseOfTheSources_AndWinOverThem()
	{
		ListSource source = new(Step("Tools/a"), Step("Fixed") with { Description = "From the source." });
		using Publishing publishing = await Publishing.StartAsync(
			source,
			builder => builder
				.AddStep(static _ => new NoopStep(), "Fixed", "V1")
				.DescribeStep(Step("Fixed") with { Description = "Registered." })).ConfigureAwait(true);

		WorkflowWorkerRegistration registration = await publishing.NextRegistrationAsync().ConfigureAwait(true);

		Assert.Equal(["Fixed", "Tools/a"], Names(registration));
		Assert.Equal("Registered.", registration.Steps[0].Description);
	}

	[Fact]
	public async Task FailingSource_KeepsItsLastList_AndIsReportedOnceUntilItSucceeds()
	{
		ListSource failing = new(Step("Tools/a"));
		ListSource other = new(Step("Tools/z"));
		using Publishing publishing = await Publishing.StartAsync(failing, builder => builder.AddStepCatalogSource((_, _) => other)).ConfigureAwait(true);
		Assert.Equal(["Tools/z", "Tools/a"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		failing.Failure = new InvalidOperationException("The source is down.");
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));
		Assert.Equal(1, publishing.Logs.Count(SOURCE_FAILED_EVENT));

		// Another source changes while this one is down.
		other.Steps = [Step("Tools/y")];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal(["Tools/y", "Tools/a"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		failing.Failure = null;
		failing.Steps = [Step("Tools/b")];
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal(["Tools/y", "Tools/b"], Names(await publishing.NextRegistrationAsync().ConfigureAwait(true)));

		failing.Failure = new InvalidOperationException("The source is down again.");
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));
		Assert.Equal(2, publishing.Logs.Count(SOURCE_FAILED_EVENT));
	}

	[Fact]
	public async Task SourceThatHangs_IsGivenUpAfterAHeartbeatInterval()
	{
		HangingSource source = new();
		using Publishing publishing = await Publishing.StartAsync(source).ConfigureAwait(true);

		// Ends the wait for the source; the worker registers without its steps.
		await publishing.ElapseAsync().ConfigureAwait(true);

		Assert.Empty((await publishing.NextRegistrationAsync().ConfigureAwait(true)).Steps);
		Assert.Equal(1, publishing.Logs.Count(SOURCE_FAILED_EVENT));

		// The source ignored its token, so it is not asked again while that read runs.
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));
		Assert.Equal(1, source.Calls);
	}

	[Fact]
	public async Task EntriesOverTheLimit_AreLeftOut_AndReportedOncePerChangedList()
	{
		WorkflowStepDescriptor[] tooMany = [.. Enumerable.Range(0, WorkflowWorkerRegistryLimits.MAX_STEPS + 1).Select(static index => Step("Tools/" + index.ToString("D4", CultureInfo.InvariantCulture)))];
		ListSource source = new(tooMany);
		using Publishing publishing = await Publishing.StartAsync(source).ConfigureAwait(true);

		Assert.Equal(WorkflowWorkerRegistryLimits.MAX_STEPS, (await publishing.NextRegistrationAsync().ConfigureAwait(true)).Steps.Count);
		await publishing.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await publishing.NextCallAsync().ConfigureAwait(true));
		Assert.Equal(1, publishing.Logs.Count(ENTRIES_DROPPED_EVENT));

		source.Steps = [.. tooMany.Select(static step => step with { Label = "Changed" })];
		await publishing.ElapseAsync().ConfigureAwait(true);
		await publishing.NextRegistrationAsync().ConfigureAwait(true);
		Assert.Equal(2, publishing.Logs.Count(ENTRIES_DROPPED_EVENT));
	}

	private static WorkflowStepDescriptor Step(string name) => new() { Name = name, Version = "V1" };

	private static string[] Names(WorkflowWorkerRegistration registration) => [.. registration.Steps.Select(static step => step.Name)];

	private sealed class NoopStep : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	private sealed class ListSource(params WorkflowStepDescriptor[] steps) : IWorkflowStepCatalogSource
	{
		public IReadOnlyList<WorkflowStepDescriptor> Steps { get; set; } = steps;

		public Exception? Failure { get; set; }

		public Task<IReadOnlyList<WorkflowStepDescriptor>> ListStepsAsync(CancellationToken cancellationToken = default)
			=> Failure is { } failure ? Task.FromException<IReadOnlyList<WorkflowStepDescriptor>>(failure) : Task.FromResult(Steps);
	}

	private sealed class HangingSource : IWorkflowStepCatalogSource
	{
		private readonly TaskCompletionSource<IReadOnlyList<WorkflowStepDescriptor>> _never = new();

		public int Calls { get; private set; }

		public Task<IReadOnlyList<WorkflowStepDescriptor>> ListStepsAsync(CancellationToken cancellationToken = default)
		{
			Calls++;
			return _never.Task;
		}
	}

	/// <summary>Keeps the id of every entry logged through it.</summary>
	private sealed class RecordingLogs : ILoggerFactory, ILogger
	{
		private readonly ConcurrentQueue<int> _events = new();

		public int Count(int eventId) => _events.Count(logged => logged == eventId);

		public ILogger CreateLogger(string categoryName) => this;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> _events.Enqueue(eventId.Id);

		public void Dispose()
		{
		}
	}

	/// <summary>A started worker with one source, over a store that records what reaches the worker registry.</summary>
	private sealed class Publishing(ServiceProvider provider, WorkflowWorker worker, RegistryStore store, SteppingTimeProvider time, RecordingLogs logs) : IDisposable
	{
		public RecordingLogs Logs => logs;

		public static async Task<Publishing> StartAsync(IWorkflowStepCatalogSource source, Action<IWorkflowWorkerBuilder>? configure = null)
		{
			RegistryStore store = new();
			SteppingTimeProvider time = new(_interval);
			ServiceCollection services = [];
			services.AddSingleton<ILoggerFactory>(static _ => new RecordingLogs());
			services.AddSingleton<IWorkflowStore>(store);
			services.AddSingleton<TimeProvider>(time);
			services.AddWorkflowWorker(
				builder =>
				{
					// The other registrations first, so a second source is read before this one.
					configure?.Invoke(builder);
					builder.AddStepCatalogSource((_, _) => source);
				},
				configureOptions: options =>
				{
					options.WorkerId = "worker-1";
					options.HeartbeatInterval = _interval;
				});
			ServiceProvider provider = services.BuildServiceProvider();

			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			RecordingLogs logs = (RecordingLogs)provider.GetRequiredService<ILoggerFactory>();
			await worker.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			return new Publishing(provider, worker, store, time, logs);
		}

		public Task<string> NextCallAsync() => store.NextCallAsync();

		public async Task<WorkflowWorkerRegistration> NextRegistrationAsync()
		{
			Assert.Equal("register", await store.NextCallAsync().ConfigureAwait(false));
			Assert.True(store.Registrations.TryDequeue(out WorkflowWorkerRegistration? registration));
			return registration;
		}

		public Task ElapseAsync() => time.ElapseAsync();

		public void Dispose()
		{
			worker.Dispose();
			provider.Dispose();
		}
	}

	private sealed class RegistryStore : ScriptedWorkflowStore, IWorkflowWorkerRegistry
	{
		private readonly Channel<string> _calls = Channel.CreateUnbounded<string>();

		public ConcurrentQueue<WorkflowWorkerRegistration> Registrations { get; } = new();

		public Task<string> NextCallAsync()
			=> _calls.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken);

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
		{
			Registrations.Enqueue(registration);
			_calls.Writer.TryWrite("register");
			return Task.CompletedTask;
		}

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
		{
			_calls.Writer.TryWrite("heartbeat");
			return Task.FromResult(true);
		}

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);
	}

	/// <summary>A clock whose delays of one length end only when the test says so; every other timer is the system's.</summary>
	private sealed class SteppingTimeProvider(TimeSpan stepped) : TimeProvider
	{
		private readonly Channel<SteppingTimer> _timers = Channel.CreateUnbounded<SteppingTimer>();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			if (dueTime != stepped)
			{
				return base.CreateTimer(callback, state, dueTime, period);
			}

			SteppingTimer timer = new(callback, state);
			_timers.Writer.TryWrite(timer);
			return timer;
		}

		/// <summary>Waits until something is waiting on this clock, then ends that wait.</summary>
		public async Task ElapseAsync()
		{
			SteppingTimer timer = await _timers.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
				.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(false);
			timer.Fire();
		}
	}

	private sealed class SteppingTimer(TimerCallback callback, object? state) : ITimer
	{
		private int _disposed;

		public void Fire()
		{
			if (Volatile.Read(ref _disposed) == 0)
			{
				callback(state);
			}
		}

		public bool Change(TimeSpan dueTime, TimeSpan period) => Volatile.Read(ref _disposed) == 0;

		public void Dispose() => Volatile.Write(ref _disposed, 1);

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
