// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="LogExtensions.DispatchScope"/> opens a scope that carries what is being dispatched, and that what a
/// workflow and its steps log meanwhile reaches the log store once, attributed and redacted, unless the worker is told
/// to keep nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class DispatchScopeTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DispatchScope_WithAnExecutionId_BeginsAScopeWithBothIds()
	{
		// Arrange
		ScopeLogger logger = new();

		// Act
		using IDisposable? scope = logger.DispatchScope("instance-1", "execution-1");

		// Assert
		Assert.NotNull(scope);
		Dictionary<string, object?> state = Assert.IsType<Dictionary<string, object?>>(Assert.Single(logger.Scopes));
		Assert.Equal("instance-1", state["InstanceId"]);
		Assert.Equal("execution-1", state["ExecutionId"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DispatchScope_WithoutAnExecutionId_CarriesANullExecutionId()
	{
		// Arrange
		ScopeLogger logger = new();

		// Act
		using IDisposable? scope = logger.DispatchScope("instance-1");

		// Assert
		Dictionary<string, object?> state = Assert.IsType<Dictionary<string, object?>>(Assert.Single(logger.Scopes));
		Assert.Equal("instance-1", state["InstanceId"]);
		Assert.Null(state["ExecutionId"]);
		Assert.True(state.ContainsKey("ExecutionId"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DispatchScope_WithANullLogger_ReturnsNull()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		IDisposable? scope = logger.DispatchScope("instance-1", "execution-1");

		// Assert
		Assert.Null(scope);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DispatchScope_ForAStep_CarriesTheTaskIdAndStepName()
	{
		// Arrange
		ScopeLogger logger = new();

		// Act
		using IDisposable? scope = logger.DispatchScope("instance-1", "execution-1", 7, "Charge");

		// Assert
		Dictionary<string, object?> state = Assert.IsType<Dictionary<string, object?>>(Assert.Single(logger.Scopes));
		Assert.Equal(7, state["TaskId"]);
		Assert.Equal("Charge", state["StepName"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowTurns_KeepEachLineOnce_ThoughLaterTurnsReplayIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingLogStore store = new();
		WorkflowLogWriter writer = BuildWriter(store);
		using WorkflowLogCaptureProvider provider = new();
		using LoggerFactory factory = new([provider]);
		ILogger log = factory.CreateLogger("Order");
		ScopeLogger otherSink = new();
		ScriptedWorkflow definition = new(async context =>
		{
			ILogger safe = context.CreateReplaySafeLogger(otherSink);
			Wrote(log, "before");
			Wrote(safe, "before");
			await context.ScheduleStep<string>("DoWork", null).ConfigureAwait(true);
			Wrote(log, "after");
			Wrote(safe, "after");
			return null;
		});

		WorkflowCheckpointRequest started = await RunTurnAsync(NewInstance(), definition, writer, ct).ConfigureAwait(true);
		_ = await RunTurnAsync(NextTurn(started, new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" }), definition, writer, ct).ConfigureAwait(true);
		await writer.FlushAsync(ct).ConfigureAwait(true);

		Assert.Equal(["before", "after"], store.Entries.Select(static kept => kept.Entry.Message));
		Assert.All(store.Entries, static kept =>
		{
			Assert.Equal("exec-1", kept.ExecutionId);
			Assert.Null(kept.Entry.TaskId);
			Assert.Equal("Order", kept.Entry.Category);
		});
		Assert.Equal(["before", "after"], otherSink.Messages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_KeepsNothingFromTheReplaysThatOnlyAnalyzeTheHistory()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingLogStore store = new();
		WorkflowLogWriter writer = BuildWriter(store);
		using WorkflowLogCaptureProvider provider = new();
		using LoggerFactory factory = new([provider]);
		ILogger log = factory.CreateLogger("Order");
		ScriptedWorkflow definition = new(async context =>
		{
			Wrote(log, "start");
			try
			{
				await context.ScheduleStep<string>("First", null).ConfigureAwait(true);
			}
			catch (Exceptions.StepFailedException)
			{
				Wrote(log, "handled");
			}

			await context.ScheduleStep<string>("Second", null).ConfigureAwait(true);
			return null;
		});

		WorkflowCheckpointRequest started = await RunTurnAsync(NewInstance(), definition, writer, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest handled = await RunTurnAsync(NextTurn(started, new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "no" }), definition, writer, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunTurnAsync(NextTurn(handled, new StepFailedRecord { EventId = -1, TaskScheduledId = 1, Reason = "no" }), definition, writer, ct).ConfigureAwait(true);
		_ = await RunTurnAsync(NextTurn(failed, new ExecutionRewoundRecord { EventId = -1, Reason = "again" }), definition, writer, ct).ConfigureAwait(true);
		await writer.FlushAsync(ct).ConfigureAwait(true);

		Assert.Equal(["start", "handled"], store.Entries.Select(static kept => kept.Entry.Message));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepDispatch_KeepsTheStepsLinesWithTaskIdAndStepName_ClassifiedValuesRedacted()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingLogStore store = new();
		WorkflowLogWriter writer = BuildWriter(store);
		using WorkflowLogCaptureProvider provider = new();
		using LoggerFactory factory = new([provider]);
		ILogger log = factory.CreateLogger("Payments");
		using StepDispatcher dispatcher = BuildStepDispatcher(writer, () => Charged(log, RedactorProvider.Default, "+14155550123"));

		_ = await dispatcher.DispatchAsync(ChargeWorkItem(), ct).ConfigureAwait(true);

		// Outside the step now: this one belongs to no execution.
		Wrote(log, "afterwards");
		await writer.FlushAsync(ct).ConfigureAwait(true);

		(string executionId, WorkflowLogEntry entry) = Assert.Single(store.Entries);
		Assert.Equal("exec-1", executionId);
		Assert.Equal(7, entry.TaskId);
		Assert.Equal("Charge", entry.StepName);
		Assert.Equal(WorkflowLogLevel.Information, entry.Level);
		Assert.Equal("Charged the card of ********0123.", entry.Message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepDispatch_WithAFailingLogStore_StillCompletesTheStep()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowLogWriter writer = BuildWriter(new RecordingLogStore { Failure = new InvalidOperationException("The log store is down.") });
		using WorkflowLogCaptureProvider provider = new();
		using LoggerFactory factory = new([provider]);
		ILogger log = factory.CreateLogger("Payments");
		using StepDispatcher dispatcher = BuildStepDispatcher(writer, () => Wrote(log, "charging"));

		WorkflowEvent response = await dispatcher.DispatchAsync(ChargeWorkItem(), ct).ConfigureAwait(true);
		await writer.FlushAsync(ct).ConfigureAwait(true);

		Assert.IsType<StepCompletedRecord>(response);
	}

	// No value leaves the option alone, as a host that configures nothing does.
	[Theory]
	[InlineData(null, 1)]
	[InlineData(false, 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWorker_KeepsWhatItsStepsLog_UnlessItOptsOut(bool? captureLogs, int linesKept)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingLogStore logs = new();
		using ProblemCollector problems = new();

		_ = await RunStepOnAWorkerAsync(new ScriptedLogWorkflowStore(logs), captureLogs, problems, ct).ConfigureAwait(true);

		Assert.Equal(linesKept, logs.Entries.Count);
		Assert.All(logs.Entries, static kept => Assert.Equal("charging", kept.Entry.Message));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWorker_OverAStoreThatKeepsNoLogs_RunsTheStepAndReportsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ProblemCollector problems = new();

		StepCompletion completion = await RunStepOnAWorkerAsync(new ScriptedWorkflowStore(), captureLogs: null, problems, ct).ConfigureAwait(true);

		WorkflowMessage response = (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!;
		Assert.IsType<StepCompletedRecord>(response.Event);
		Assert.True(problems.IsEmpty, problems.Report);
	}

	[LocalizedLoggerMessage(LogLevel.Information, "{Line}")]
	private static partial void Wrote(ILogger logger, string line);

	[LocalizedLoggerMessage(LogLevel.Information, "Charged the card of {PhoneNumber}.")]
	private static partial void Charged(ILogger logger, IRedactorProvider redactors, [PhoneNumberData] string phoneNumber);

	private static WorkflowLogWriter BuildWriter(IWorkflowLogStore store)
		=> new(store, WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES, WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION, NullLogger.Instance);

	/// <summary>
	/// Runs one step, which logs one line, on a worker registered as a host registers it, and stops the worker gently so
	/// that what it queued for the log store is written.
	/// </summary>
	/// <param name="store">The store the worker claims the step from.</param>
	/// <param name="captureLogs">What the host sets the capture option to, or <see langword="null"/> to leave it alone.</param>
	/// <param name="problems">Collects what is reported as a warning or worse.</param>
	/// <param name="cancellationToken">A token to stop waiting.</param>
	private static async Task<StepCompletion> RunStepOnAWorkerAsync(ScriptedWorkflowStore store, bool? captureLogs, ProblemCollector problems, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(store);
		services.AddLogging(logging => logging.AddProvider(problems));
		services.AddWorkflowWorker(
			builder => builder.AddStep(
				scoped => new ScriptedStep(() => Wrote(scoped.GetRequiredService<ILoggerFactory>().CreateLogger("Payments"), "charging")),
				"Charge",
				"1"),
			configureOptions: options =>
			{
				if (captureLogs is { } capture)
				{
					options.CaptureLogs = capture;
				}
			});

		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage scheduled = new() { Instance = instance, Event = new StepScheduledRecord { EventId = 7, Name = "Charge", Version = "1" } };
		store.EnqueueStep(new StepClaim
		{
			MessageId = "step-1",
			InstanceId = instance.InstanceId,
			ExecutionId = "exec-1",
			LockToken = "tok-1",
			LockedUntil = DateTime.UtcNow.AddMinutes(10),
			Payload = JsonPayloadSerializer.Default.Serialize(scheduled)!,
		});

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
		await worker.StartAsync(cancellationToken).ConfigureAwait(false);
		StepCompletion completion = await store.CompletionFor("step-1").WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(false);
		await worker.StopAsync(forced: false, cancellationToken).ConfigureAwait(false);

		return completion;
	}

	private static StepDispatcher BuildStepDispatcher(WorkflowLogWriter writer, Action body)
	{
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Charge", version: null, _ => new ScriptedStep(body)));

		return new StepDispatcher("steps", static (_, _) => Task.FromResult<StepWorkItem?>(null), static (_, _) => Task.CompletedTask, catalog)
		{
			LogWriter = writer,
		};
	}

	private static StepWorkItem ChargeWorkItem() => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
			Event = new StepScheduledRecord { EventId = 7, Name = "Charge", Input = "\"card-4111\"" },
		},
	};

	private static WorkflowWorkItem NewInstance()
	{
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		return new WorkflowWorkItem
		{
			InstanceId = instance.InstanceId,
			ExecutionId = "exec-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "Order", Instance = instance }, Instance = instance }],
		};
	}

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, WorkflowEvent arrived)
		=> new()
		{
			InstanceId = previous.WorkItem.InstanceId,
			ExecutionId = previous.WorkItem.ExecutionId,
			ReplayState = new WorkflowReplayState(previous.ReplayState.Events),
			NewMessages = [new WorkflowMessage { Event = arrived, Instance = new WorkflowInstanceId { InstanceId = previous.WorkItem.InstanceId } }],
		};

	/// <summary>Dispatches one batch, and returns its checkpoint once the dispatcher is done with it.</summary>
	private static async Task<WorkflowCheckpointRequest> RunTurnAsync(WorkflowWorkItem workItem, WorkflowDefinition definition, WorkflowLogWriter writer, CancellationToken cancellationToken)
	{
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("Order", version: null, _ => definition));
		int served = 0;

		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			LogWriter = writer,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
		WorkflowCheckpointRequest checkpoint = await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(false);

		// Graceful, so the batch is finished with, its logs handed over included.
		await dispatcher.StopAsync(forced: false, cancellationToken).ConfigureAwait(false);
		return checkpoint;
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context);
	}

	private sealed class ScriptedStep(Action body) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input)
		{
			body();
			return Task.FromResult<string?>("\"charged\"");
		}
	}

	/// <summary>A scripted store with the log facet.</summary>
	private sealed class ScriptedLogWorkflowStore(RecordingLogStore logs) : ScriptedWorkflowStore, IWorkflowLogStore
	{
		public Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
			=> logs.AppendLogsAsync(request, cancellationToken);

		public Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
			=> logs.GetLogsAsync(query, cancellationToken);
	}

	/// <summary>Keeps the messages of every warning and worse, from whichever category.</summary>
	private sealed class ProblemCollector : ILoggerProvider, ILogger
	{
		private readonly ConcurrentQueue<string> _messages = new();

		public bool IsEmpty => _messages.IsEmpty;

		// Whole, as a failed assertion shows it: xUnit cuts each item of a collection short, exception and all.
		public string Report => string.Join(Environment.NewLine, _messages);

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (IsEnabled(logLevel))
			{
				string message = formatter(state, exception);
				_messages.Enqueue(exception is null ? message : $"{message}{Environment.NewLine}{exception}");
			}
		}

		public void Dispose()
		{
		}
	}

	/// <summary>Keeps what is appended, or fails every append.</summary>
	private sealed class RecordingLogStore : IWorkflowLogStore
	{
		private readonly Lock _gate = new();
		private readonly List<(string ExecutionId, WorkflowLogEntry Entry)> _entries = [];

		public Exception? Failure { get; init; }

		public IReadOnlyList<(string ExecutionId, WorkflowLogEntry Entry)> Entries
		{
			get
			{
				lock (_gate)
				{
					return [.. _entries];
				}
			}
		}

		public Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
		{
			if (Failure is not null)
			{
				return Task.FromException(Failure);
			}

			lock (_gate)
			{
				_entries.AddRange(request.Entries.Select(entry => (request.ExecutionId, entry)));
			}

			return Task.CompletedTask;
		}

		public Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}

	/// <summary>
	/// Records the state of every scope that is begun, and every message written.
	/// </summary>
	private sealed class ScopeLogger : ILogger
	{
		public List<object> Scopes { get; } = [];

		public List<string> Messages { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			Scopes.Add(state);
			return NullScope.Instance;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Messages.Add(formatter(state, exception));
	}

	/// <summary>
	/// A scope that does nothing when disposed.
	/// </summary>
	private sealed class NullScope : IDisposable
	{
		public static NullScope Instance { get; } = new();

		public void Dispose()
		{
		}
	}
}
