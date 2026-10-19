// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the engine's tracing: a workflow's trace begins at the client, is persisted onto the
/// history records that carry it, and is what every later turn and step parents off.
/// </summary>
/// <remarks>
/// <strong>The rooting test is the one that matters most.</strong> <c>StartActivity</c> silently falls back to
/// <see cref="Activity.Current"/> whenever the context it is handed is <c>default</c>, and on the dispatch path
/// <see cref="Activity.Current"/> is routinely non-null and completely unrelated — the pump hands each work item to
/// <see cref="Task.Run(Func{Task})"/>, which flows whatever <see cref="System.Threading.ExecutionContext"/> was
/// captured when the worker started. Without the explicit clearing in <c>EngineTracing.StartRooted</c>, every turn
/// with no persisted parent attaches to the host's startup activity for the life of the process, and every history
/// row written before this shipped has no persisted parent. So this is the common case, not an edge.
/// <para>
/// Each test injects its own <see cref="ActivitySource"/> and filters by <em>reference</em>, exactly as
/// <c>EngineMetricsTests</c>' recorder filters by meter instance: test classes run concurrently and an
/// <see cref="ActivityListener"/> is process-global, so a name filter would capture other classes' spans. The
/// production source NAME is pinned separately, as literal contract.
/// </para>
/// </remarks>
public sealed class EngineTracingTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SourceName_IsTheShippedContract()
	{
		// Pinned as a literal: it is what a deployment passes to AddSource(), and nothing in DI overrides it.
		Assert.Equal("GoldBull.Workflow.Engine", EngineTracing.Source.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartRooted_WithNoParentContext_DoesNotInheritTheAmbientActivity()
	{
		using ActivitySource source = new("EngineTracingTests.Rooting");
		using SpanRecorder recorder = new(source);

		// A plain Activity rather than one from a source: it becomes Activity.Current with no listener needed, which
		// is exactly the ambient value StartRooted must refuse to inherit.
		using Activity ambient = new("unrelated");
		ambient.Start();

		using (Activity? rooted = EngineTracing.StartRooted(source, "workflow:Greeter", ActivityKind.Server, default))
		{
			Assert.NotNull(rooted);
			Assert.Null(rooted.Parent);
			Assert.NotEqual(ambient.TraceId, rooted.TraceId);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartRooted_WithAParentContext_UsesIt()
	{
		using ActivitySource source = new("EngineTracingTests.Parenting");
		using SpanRecorder recorder = new(source);

		ActivityContext parent = EngineTracing.ParseContext("00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01", null);

		using Activity? child = EngineTracing.StartRooted(source, "workflow:Greeter", ActivityKind.Server, parent);

		Assert.NotNull(child);
		Assert.Equal(parent.TraceId, child.TraceId);
		Assert.Equal(parent.SpanId, child.ParentSpanId);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not-a-traceparent")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ParseContext_MissingOrMalformed_DegradesToDefaultRatherThanThrowing(string? traceParent)
	{
		// Every history row written before this slice has no context at all; that must stay a non-event.
		Assert.Equal(default, EngineTracing.ParseContext(traceParent, null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Capture_OverlongTraceState_IsDroppedRatherThanTruncated()
	{
		using ActivitySource source = new("EngineTracingTests.TraceState");
		using SpanRecorder recorder = new(source);

		using Activity? activity = source.StartActivity("span");
		Assert.NotNull(activity);
		activity.TraceStateString = new string('a', EngineTracing.MAX_TRACE_STATE_LENGTH + 1);

		(string? traceParent, string? traceState) = EngineTracing.Capture(activity);

		// Truncated tracestate is not valid W3C, and a malformed value is worse than none.
		Assert.NotNull(traceParent);
		Assert.Null(traceState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Client_StartWorkflow_EmitsAProducerSpan_AndPersistsItsContextOnTheStartRecord()
	{
		// Without this the whole slice is inert: a worker only ever re-parents from what was persisted at start, and
		// in a console app or hosted service there is no ambient activity for the client to read instead.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.Client");
		using SpanRecorder recorder = new(source);
		RecordingStore store = new();

		WorkflowClient client = new(store) { ActivitySource = source };
		await client.StartWorkflowAsync("i-1", "Greeter", null, null, ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("create_workflow:Greeter", span.OperationName);
		Assert.Equal(ActivityKind.Producer, span.Kind);

		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(store.LastStartEvent);
		Assert.Equal(span.Id, started.TraceParent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Client_Rewind_EmitsAProducerSpan_AndPersistsItsContextOnTheRewoundRecord()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.ClientRewind");
		using SpanRecorder recorder = new(source);
		RecordingStore store = new();

		WorkflowClient client = new(store) { ActivitySource = source };
		await client.RewindAsync("i-1", "retry", ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);

		// Unsuffixed: an instance id in a span name is the archetypal excessive-cardinality mistake.
		Assert.Equal("rewind_workflow", span.OperationName);

		ExecutionRewoundRecord rewound = Assert.IsType<ExecutionRewoundRecord>(store.LastSentEvent);
		Assert.Equal(span.Id, rewound.TraceParent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_Dispatch_EmitsAServerSpanParentedFromWhatTheSchedulingTurnPersisted()
	{
		using ActivitySource source = new("EngineTracingTests.Step");
		using SpanRecorder recorder = new(source);
		ActivityContext scheduling = EngineTracing.ParseContext("00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01", null);

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) => Task.FromResult(input))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { ActivitySource = source };

		await dispatcher.DispatchAsync(StepItem("Echo", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("step:Echo", span.OperationName);
		Assert.Equal(ActivityKind.Server, span.Kind);
		Assert.Equal(scheduling.TraceId, span.TraceId);
		Assert.Equal("completed", span.GetTagItem("workflow.outcome"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_Unregistered_RewritesTheDisplayNameSoAFreeFormNameNeverBecomesASpanName()
	{
		using ActivitySource source = new("EngineTracingTests.StepUnresolved");
		using SpanRecorder recorder = new(source);

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Registered", null, _ => new ScriptedStep((_, _) => Task.FromResult<string?>(null))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { ActivitySource = source };

		await dispatcher.DispatchAsync(StepItem("NotRegistered", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("step:<unresolved>", span.DisplayName);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_StampsItsOwnContextOnBothCopiesOfAScheduledStep()
	{
		// The history copy and the outbound message copy are two independent instances with hand-listed identical
		// initializers. Replay reads one and the step dispatcher reads the other, so stamping only one would
		// desynchronize what a step parents off from what a later replay records.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.Turn");
		using SpanRecorder recorder = new(source);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(
			source,
			new ScriptedWorkflow(async (context, _) => await context.ScheduleStep<string>("Echo", null, "hi").ConfigureAwait(false)),
			ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("workflow:Greeter", span.OperationName);
		Assert.Equal(ActivityKind.Server, span.Kind);

		StepScheduledRecord message = Assert.IsType<StepScheduledRecord>(Assert.Single(request.StepMessages).Event);
		StepScheduledRecord history = Assert.Single(request.ReplayState.NewEvents.OfType<StepScheduledRecord>());

		Assert.Equal(span.Id, message.TraceParent);
		Assert.Equal(span.Id, history.TraceParent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_StampsAChildSubWorkflowsStartRecord_SoAFanOutStaysOneTrace()
	{
		// The child's ExecutionStartedRecord is the ONLY parent-to-child carrier the engine has: the parent-side
		// history record is a SubWorkflowCreatedRecord, which carries no context.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.SubWorkflow");
		using SpanRecorder recorder = new(source);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(
			source,
			new ScriptedWorkflow(async (context, _) => await context.CreateSubWorkflow<string>("Child", null, "child-1", null).ConfigureAwait(false)),
			ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		ExecutionStartedRecord childStart = Assert.Single(request.WorkflowMessages.Select(m => m.Event).OfType<ExecutionStartedRecord>());

		Assert.Equal(span.Id, childStart.TraceParent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_StampsItsOwnContextOnACreatedTimer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime fireAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		using ActivitySource source = new("EngineTracingTests.Timer");
		using SpanRecorder recorder = new(source);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(
			source,
			new ScriptedWorkflow(CreateTimerAndReturn),
			ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		TimerCreatedRecord history = Assert.Single(request.ReplayState.NewEvents.OfType<TimerCreatedRecord>());

		Assert.Equal(span.Id, history.TraceParent);

		async Task<string?> CreateTimerAndReturn(WorkflowRunContext context, string? input)
		{
			await context.CreateTimer(fireAt, 0).ConfigureAwait(true);
			return "unreachable";
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_ProcessingAFiredTimer_LinksBackToTheTurnThatCreatedIt()
	{
		// The resuming turn's span is still rooted from the execution-start parent (unset here), but it must
		// additionally link back to the specific turn that created the timer — without that link, a
		// long-running suspend/resume loses which turn asked for the wait in the first place.
		const string timerTraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime fireAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		using ActivitySource source = new("EngineTracingTests.TimerFired");
		using SpanRecorder recorder = new(source);
		ActivityContext creationContext = EngineTracing.ParseContext(timerTraceParent, null);

		WorkflowWorkItem workItem = new()
		{
			InstanceId = _instance.InstanceId,
			ExecutionId = _instance.ExecutionId!,
			ReplayState = new WorkflowReplayState(
			[
				new ExecutionStartedRecord { EventId = -1, Name = "Greeter", Instance = _instance },
				new TimerCreatedRecord { EventId = 0, FireAt = fireAt, TraceParent = timerTraceParent },
			]),
			NewMessages = [new WorkflowMessage { Event = new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = fireAt }, Instance = _instance }],
		};

		await RunSingleBatchAsync(
			source,
			workItem,
			new ScriptedWorkflow(AwaitTimerAndReturn),
			ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		ActivityLink link = Assert.Single(span.Links);
		Assert.Equal(creationContext.TraceId, link.Context.TraceId);
		Assert.Equal(creationContext.SpanId, link.Context.SpanId);

		async Task<string?> AwaitTimerAndReturn(WorkflowRunContext context, string? input)
		{
			await context.CreateTimer(fireAt, 0).ConfigureAwait(true);
			return "done";
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_ThrowsUnhandledException_RecordsAnExceptionEventOnTheSpan()
	{
		using ActivitySource source = new("EngineTracingTests.StepException");
		using SpanRecorder recorder = new(source);

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Boom", null, _ => new ScriptedStep((_, _) => throw new InvalidOperationException("step boom"))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { ActivitySource = source };

		await dispatcher.DispatchAsync(StepItem("Boom", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		ActivityEvent exceptionEvent = Assert.Single(span.Events, e => string.Equals(e.Name, "exception", StringComparison.Ordinal));
		Assert.Equal("System.InvalidOperationException", TagValue(exceptionEvent, "exception.type"));
		Assert.Equal("step boom", TagValue(exceptionEvent, "exception.message"));

		// The bounded category (InvalidOperationException classifies as CallerOrConfig) reaches the span
		// alongside the exception event, as a fixed-cardinality attribute safe to filter/group traces by.
		Assert.Equal(nameof(FailureCategory.CallerOrConfig), span.GetTagItem(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_WorkAborted_StillRecordsAnExceptionEventBeforePropagating()
	{
		// The structural gap this closes: WorkAbortedException means "not performed", not "failed", but the span
		// was already marked Error by the existing finally regardless — without this, that Error status carried
		// no record of why. Recording the event must not change what still propagates to the caller.
		using ActivitySource source = new("EngineTracingTests.StepAborted");
		using SpanRecorder recorder = new(source);

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, _) => throw new WorkAbortedException("session lost"))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { ActivitySource = source };

		await Assert.ThrowsAsync<WorkAbortedException>(() => dispatcher.DispatchAsync(StepItem("Echo", null), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		ActivityEvent exceptionEvent = Assert.Single(span.Events, e => string.Equals(e.Name, "exception", StringComparison.Ordinal));
		Assert.Equal("session lost", TagValue(exceptionEvent, "exception.message"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_WorkflowBodyThrows_RecordsAnExceptionEventOnTheSpan()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.TurnException");
		using SpanRecorder recorder = new(source);

		await RunSingleBatchAsync(
			source,
			new ScriptedWorkflow((_, _) => Task.FromException<string?>(new InvalidOperationException("workflow boom"))),
			ct).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		ActivityEvent exceptionEvent = Assert.Single(span.Events, e => string.Equals(e.Name, "exception", StringComparison.Ordinal));
		Assert.Equal("System.InvalidOperationException", TagValue(exceptionEvent, "exception.type"));
		Assert.Equal("workflow boom", TagValue(exceptionEvent, "exception.message"));
		Assert.Equal(nameof(FailureCategory.CallerOrConfig), span.GetTagItem(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE));
	}

	private static object? TagValue(ActivityEvent activityEvent, string key) => activityEvent.Tags.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.Ordinal)).Value;

	private static StepWorkItem StepItem(string name, string? traceParent) => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 7, Name = name, TraceParent = traceParent },
		},
	};

	private static Task<WorkflowCheckpointRequest> RunSingleBatchAsync(ActivitySource source, WorkflowDefinition definition, CancellationToken cancellationToken)
		=> RunSingleBatchAsync(source, NewInstanceWorkItem(), definition, cancellationToken);

	private static WorkflowWorkItem NewInstanceWorkItem() => new()
	{
		InstanceId = _instance.InstanceId,
		ReplayState = new WorkflowReplayState(),
		NewMessages =
		[
			new WorkflowMessage
			{
				Event = new ExecutionStartedRecord { EventId = -1, Name = "Greeter", Instance = _instance },
				Instance = _instance,
			},
		],
	};

	private static async Task<WorkflowCheckpointRequest> RunSingleBatchAsync(ActivitySource source, WorkflowWorkItem workItem, WorkflowDefinition definition, CancellationToken cancellationToken)
	{
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("Greeter", null, _ => definition));

		int fetchCount = 0;
		using WorkflowDispatcher dispatcher = new(
			"workflows",
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			ActivitySource = source,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);

		return result;
	}

	private sealed class ScriptedStep(Func<StepRunContext, string?, Task<string?>> run) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => run(context, input);
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	/// <summary>Captures every span one <see cref="ActivitySource"/> completes.</summary>
	/// <remarks>
	/// Filters on source <em>reference</em>, not name — an <see cref="ActivityListener"/> is process-global and test
	/// classes run concurrently, so a name filter would capture other classes' spans. <c>Sample</c> must return
	/// <see cref="ActivitySamplingResult.AllData"/> or <c>StartActivity</c> returns <see langword="null"/> and
	/// nothing is recorded at all.
	/// </remarks>
	private sealed class SpanRecorder : IDisposable
	{
		private readonly ActivityListener _listener;
		private readonly List<Activity> _finished = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public SpanRecorder(ActivitySource source)
		{
			_listener = new ActivityListener
			{
				ShouldListenTo = candidate => ReferenceEquals(candidate, source),
				Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
				SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData,
				ActivityStopped = activity =>
				{
					lock (_gate)
					{
						_finished.Add(activity);
					}
				},
			};

			ActivitySource.AddActivityListener(_listener);
		}

		public IReadOnlyList<Activity> Finished
		{
			get
			{
				lock (_gate)
				{
					return [.. _finished];
				}
			}
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_listener.Dispose();
		}
	}

	/// <summary>The narrowest store that lets a client call be observed: it keeps what was written and refuses everything else.</summary>
	/// <remarks>
	/// Every member the client does not touch throws rather than returning a default, so this fake can never make a
	/// test pass by quietly doing nothing — the same shape <c>WorkflowClientTests</c>' own fake uses.
	/// </remarks>
	private sealed class RecordingStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public WorkflowEvent? LastStartEvent { get; private set; }

		public WorkflowEvent? LastSentEvent { get; private set; }

		public string HubName => "test-hub";

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		{
			LastStartEvent = System.Text.Json.JsonSerializer.Deserialize<WorkflowMessage>(request.StartMessagePayload, Serializing.WorkflowJson.Wire)?.Event;
			return Task.CompletedTask;
		}

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		{
			LastSentEvent = System.Text.Json.JsonSerializer.Deserialize<WorkflowMessage>(messages[0].Payload, Serializing.WorkflowJson.Wire)?.Event;
			return Task.CompletedTask;
		}

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
