// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="StepDispatcher"/>'s exception taxonomy and response shaping.
/// </summary>
/// <remarks>
/// The taxonomy is not just "four kinds of failure" — <em>where</em> each one is caught is observable to user
/// middleware, and that ordering is the part most easily lost in a port. A generic step exception is caught
/// <em>inside</em> the pipeline's terminal stage, so middleware sees a perfectly normal return with a failure
/// record already stashed; a <see cref="StepFailureException"/> propagates <em>out</em> through the middleware
/// chain to an outer handler. <c>MiddlewareObservesNormalReturn</c>/<c>MiddlewareObservesTheThrow</c> below pin
/// both directions with a middleware that records whether <c>await next()</c> threw.
/// </remarks>
public sealed class StepDispatcherTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepSucceeds_RecordsCompletedWithTheResult()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, input) => Task.FromResult<string?>(input)));

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("Echo", "\"hello\""), TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepCompletedRecord completed = Assert.IsType<StepCompletedRecord>(response);
		Assert.Equal("\"hello\"", completed.Result);
		Assert.Equal(7, completed.TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepThrowsGenericException_RecordsFailure_AndMiddlewareObservesNormalReturn()
	{
		bool? nextThrew = null;
		using StepDispatcher dispatcher = Build(("Boom", (_, _) => throw new InvalidOperationException("step boom")));
		dispatcher.Use(async (_, next) =>
		{
			try
			{
				await next().ConfigureAwait(false);
				nextThrew = false;
			}
			catch (InvalidOperationException)
			{
				nextThrew = true;
				throw;
			}
		});

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("Boom", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// The catch lives INSIDE the terminal stage, so middleware never sees the exception at all.
		Assert.False(nextThrew);
		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Equal(7, failed.TaskScheduledId);
		Assert.Equal("System.InvalidOperationException", failed.FailureDetails?.ErrorType);
		Assert.Equal("step boom", failed.FailureDetails?.ErrorMessage);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepThrowsStepFailureException_ReusesItsFailureDetails_AndMiddlewareObservesTheThrow()
	{
		bool? nextThrew = null;
		FailureDetails declared = new("Contoso.PaymentDeclined", "card expired");
		using StepDispatcher dispatcher = Build(("Charge", (_, _) => throw new StepFailureException("card expired", declared)));
		dispatcher.Use(async (_, next) =>
		{
			try
			{
				await next().ConfigureAwait(false);
				nextThrew = false;
			}
			catch (StepFailureException)
			{
				nextThrew = true;
				throw;
			}
		});

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("Charge", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// This one propagates OUT through the chain — the opposite of the generic case above.
		Assert.True(nextThrew);
		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Same(declared, failed.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_UnregisteredStep_RecordsAnObservableFailure_RatherThanAbandoning()
	{
		// Resolution happens inside the terminal stage precisely so this is a failure the workflow can observe
		// and handle, not a work item that abandons and is retried forever.
		using StepDispatcher dispatcher = Build(("Registered", (_, _) => Task.FromResult<string?>(null)));

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("NotRegistered", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Contains("NotRegistered", failed.Reason, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_MiddlewareShortCircuitsWithoutCallingNext_DefaultsToCompletedWithNullResult()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, _) => Task.FromResult<string?>("unreached")));
		dispatcher.Use((_, _) => Task.CompletedTask);

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("Echo", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepCompletedRecord completed = Assert.IsType<StepCompletedRecord>(response);
		Assert.Null(completed.Result);
		Assert.Equal(7, completed.TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_MiddlewareThrowsUnrelatedException_Propagates_SoTheWorkItemIsAbandoned()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, _) => Task.FromResult<string?>("ok")));
		dispatcher.Use((_, _) => throw new TimeoutException("storage unreachable"));

		await Assert.ThrowsAsync<TimeoutException>(() => dispatcher.DispatchAsync(WorkItem("Echo", null), TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_WorkAborted_Propagates_SoTheWorkItemIsAbandonedWithoutRecordingAFailure()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, _) => throw new WorkAbortedException("session lost")));

		await Assert.ThrowsAsync<WorkAbortedException>(() => dispatcher.DispatchAsync(WorkItem("Echo", null), TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_CancellationDuringStepRun_ThrowsWorkAbortedException_NotAStepFailedRecord()
	{
		// A step that observes the token it was handed (context.CancellationToken — the dispatcher's own abort/
		// lease-loss token when run through the pump) and throws in response must be treated the same as any other
		// abort: "not performed," never recorded as a StepFailedRecord the workflow would observe as a genuine
		// failure for work that never actually finished.
		using StepDispatcher dispatcher = Build(("Echo", (context, _) =>
		{
			context.CancellationToken.ThrowIfCancellationRequested();
			return Task.FromResult<string?>("unreached");
		}
		));

		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<WorkAbortedException>(
			() => dispatcher.DispatchAsync(WorkItem("Echo", null), cancellation.Token)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepThrowsACancellationWhileItsTokenIsNotCancelled_RecordsAFailure_NotAWorkAbort()
	{
		// Pins the existing engine behaviour that the ticket-dedup steps rely on: an OperationCanceledException is an abort only when the
		// dispatcher's own token is cancelled. One raised for another reason (an HttpClient timeout surfaces as a TaskCanceledException with a
		// TimeoutException inside) is an ordinary step failure, in the Canceled category.
		using StepDispatcher dispatcher = Build(("Echo", (_, _) => throw new TaskCanceledException("the request timed out", new TimeoutException("inner"))));

		WorkflowEvent response = await dispatcher.DispatchAsync(WorkItem("Echo", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Equal(7, failed.TaskScheduledId);
		Assert.Equal(typeof(TaskCanceledException).FullName, failed.FailureDetails?.ErrorType);
		Assert.Equal(FailureCategory.Canceled, failed.FailureDetails?.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepCompletesWithinAttemptTimeout_RecordsCompleted()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, input) => Task.FromResult<string?>(input)));

		WorkflowEvent response = await dispatcher.DispatchAsync(
			WorkItem("Echo", "\"hello\"", attemptTimeout: TimeSpan.FromSeconds(30)),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepCompletedRecord completed = Assert.IsType<StepCompletedRecord>(response);
		Assert.Equal("\"hello\"", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_StepExceedsItsAttemptTimeout_RecordsATimedOutFailure_NotAWorkAbort()
	{
		// A real (tiny) timeout raced against a step that cooperatively observes its token and never otherwise
		// completes -- the same real-clock convention this repo's other timer-driven tests use, since there is no
		// fake TimeProvider dependency to fast-forward one instead.
		using StepDispatcher dispatcher = Build(("Slow", async (context, _) =>
		{
			await Task.Delay(Timeout.Infinite, context.CancellationToken).ConfigureAwait(false);
			return "unreached";
		}
		));

		WorkflowEvent response = await dispatcher.DispatchAsync(
			WorkItem("Slow", null, attemptTimeout: TimeSpan.FromMilliseconds(20)),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Equal(typeof(StepTimeoutException).FullName, failed.FailureDetails?.ErrorType);
		Assert.Equal(FailureCategory.Transient, failed.FailureDetails?.Category);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_AbortedWhileAnAttemptTimeoutIsAlsoSet_StillThrowsWorkAbortedException()
	{
		// The abort token, not the attempt timeout, is what actually fired here -- must still be treated as an
		// abort (no StepFailedRecord), exactly as if no AttemptTimeout had ever been set.
		using StepDispatcher dispatcher = Build(("Echo", (context, _) =>
		{
			context.CancellationToken.ThrowIfCancellationRequested();
			return Task.FromResult<string?>("unreached");
		}
		));

		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<WorkAbortedException>(() => dispatcher.DispatchAsync(
			WorkItem("Echo", null, attemptTimeout: TimeSpan.FromMinutes(5)),
			cancellation.Token)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_WithScopeFactory_ExposesScopedProviderToMiddleware()
	{
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		using StepDispatcher dispatcher = Build(provider.GetRequiredService<IServiceScopeFactory>(), ("Echo", (_, input) => Task.FromResult<string?>(input)));

		IServiceProvider? observed = null;
		dispatcher.Use((context, next) =>
		{
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.DispatchAsync(WorkItem("Echo", "\"hello\""), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotNull(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_WithoutScopeFactory_LeavesProviderUnset()
	{
		using StepDispatcher dispatcher = Build(("Echo", (_, input) => Task.FromResult<string?>(input)));

		bool middlewareRan = false;
		IServiceProvider? observed = null;
		dispatcher.Use((context, next) =>
		{
			middlewareRan = true;
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.DispatchAsync(WorkItem("Echo", "\"hello\""), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(middlewareRan);
		Assert.Null(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_ThroughTheProcessLoop_PushesACorrelationScopeCarryingInstanceAndExecutionId()
	{
		// DispatchAsync alone (every test above) never exercises DispatchScope — that scope wraps the private
		// ProcessAsync the pump calls, so this is the one test that drives the dispatcher through StartAsync
		// rather than calling DispatchAsync directly.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		ResponseRecorder recorder = new();
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) => Task.FromResult<string?>(input))));

		using StepDispatcher dispatcher = new("steps", FetchOnce(WorkItem("Echo", "\"hello\"")), recorder.Handle, catalog)
		{
			Logger = logger,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.FirstResponse.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		IReadOnlyDictionary<string, object?> scope = Assert.Single(logger.Scopes);
		Assert.Equal(_instance.InstanceId, scope["InstanceId"]);
		Assert.Equal(_instance.ExecutionId, scope["ExecutionId"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountExceedsMax_RespondsWithANonRetriableFailureWithoutRunningTheStep()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool stepRan = false;
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) =>
		{
			stepRan = true;
			return Task.FromResult(input);
		})));

		StepWorkItem workItem = WorkItem("Echo", "\"hello\"");
		workItem.DequeueCount = 11;

		ResponseRecorder recorder = new();
		using StepDispatcher dispatcher = new("steps", FetchOnce(workItem), recorder.Handle, catalog)
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowEvent response = await recorder.FirstResponse.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(stepRan);
		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		Assert.Equal(7, failed.TaskScheduledId);
		Assert.NotNull(failed.FailureDetails);
		Assert.True(failed.FailureDetails!.IsNonRetriable);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, failed.FailureDetails.ErrorType);
		Assert.Equal("11", failed.FailureDetails.Properties?["attempts"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountBelowMax_StillRunsTheStep()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool stepRan = false;
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) =>
		{
			stepRan = true;
			return Task.FromResult(input);
		})));

		StepWorkItem workItem = WorkItem("Echo", "\"hello\"");
		workItem.DequeueCount = 5;

		ResponseRecorder recorder = new();
		using StepDispatcher dispatcher = new("steps", FetchOnce(workItem), recorder.Handle, catalog)
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowEvent response = await recorder.FirstResponse.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(stepRan);
		Assert.IsType<StepCompletedRecord>(response);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MaxDeliveryAttemptsZero_DisablesPoisoning_EvenWithAHugeDequeueCount()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool stepRan = false;
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) =>
		{
			stepRan = true;
			return Task.FromResult(input);
		})));

		StepWorkItem workItem = WorkItem("Echo", "\"hello\"");
		workItem.DequeueCount = 1_000;

		ResponseRecorder recorder = new();
		using StepDispatcher dispatcher = new("steps", FetchOnce(workItem), recorder.Handle, catalog)
		{
			MaxDeliveryAttempts = 0,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowEvent response = await recorder.FirstResponse.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(stepRan);
		Assert.IsType<StepCompletedRecord>(response);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_TellsTheStepTheNameAndVersionItWasScheduledAs()
	{
		(string? Name, string? Version) seen = default;
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("tenant/Echo", "V2", _ => new ScriptedStep((context, input) =>
		{
			seen = (context.StepName, context.StepVersion);
			return Task.FromResult(input);
		})));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog);
		StepWorkItem workItem = new()
		{
			Id = "wi-1",
			LockedUntilUtc = DateTime.MaxValue,
			Message = new WorkflowMessage
			{
				Instance = _instance,
				Event = new StepScheduledRecord { EventId = 7, Name = "tenant/Echo", Version = "V2" },
			},
		};

		await dispatcher.DispatchAsync(workItem, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(("tenant/Echo", "V2"), seen);
	}

	private static Func<TimeSpan, CancellationToken, Task<StepWorkItem?>> FetchOnce(StepWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static StepWorkItem WorkItem(string name, string? input, TimeSpan? attemptTimeout = null) => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 7, Name = name, Input = input, AttemptTimeout = attemptTimeout },
		},
	};

	private static StepDispatcher Build(params (string Name, Func<StepRunContext, string?, Task<string?>> Run)[] steps)
		=> Build(scopeFactory: null, steps);

	private static StepDispatcher Build(IServiceScopeFactory? scopeFactory, params (string Name, Func<StepRunContext, string?, Task<string?>> Run)[] steps)
	{
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		foreach ((string name, Func<StepRunContext, string?, Task<string?>> run) in steps)
		{
			catalog.Add(new InstanceFactory<StepDefinition>(name, null, _ => new ScriptedStep(run)));
		}

		return new StepDispatcher("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog)
		{
			ServiceScopeFactory = scopeFactory,
		};
	}

	private sealed class ScriptedStep(Func<StepRunContext, string?, Task<string?>> run) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => run(context, input);
	}

	private sealed class ResponseRecorder
	{
		private readonly TaskCompletionSource<WorkflowEvent> _first = new();

		public Task<WorkflowEvent> FirstResponse => _first.Task;

		public Task Handle(StepWorkItem workItem, WorkflowEvent response)
		{
			_first.TrySetResult(response);
			return Task.CompletedTask;
		}
	}

	/// <summary>Captures every correlation scope a dispatcher pushes, for <see cref="Dispatch_ThroughTheProcessLoop_PushesACorrelationScopeCarryingInstanceAndExecutionId"/>.</summary>
	/// <remarks>Snapshots under lock on read, not just on write — a still-in-flight background write can otherwise race a test enumerating the live list.</remarks>
	private sealed class CapturingLogger : ILogger
	{
		private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

		public IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes
		{
			get
			{
				lock (_scopes)
				{
					return [.. _scopes];
				}
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull
		{
			if (state is IReadOnlyDictionary<string, object?> scope)
			{
				lock (_scopes)
				{
					_scopes.Add(scope);
				}
			}

			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
		}
	}
}
