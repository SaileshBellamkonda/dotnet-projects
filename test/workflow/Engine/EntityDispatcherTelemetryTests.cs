// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what <see cref="EntityDispatcher"/> reports about itself: one measurement per batch, one per
/// operation, and one span per batch linked to whoever signalled it.
/// </summary>
/// <remarks>
/// <strong>The cardinality assertions are the point of the metric tests.</strong> An entity's key is
/// caller-chosen and unbounded by construction — one per customer, per order, per tenant — so tagging a
/// measurement with it would mint a new time series per key and take the metrics backend down rather than
/// describe the system. The tests therefore assert not only that the entity <em>name</em> is present but that
/// the key and the operation name are absent, because the failure they guard against is silent, gradual, and
/// expensive.
/// </remarks>
public sealed class EntityDispatcherTelemetryTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Committed_RecordsOneBatchAndOneOperationPerSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EntityDispatcherTelemetryTests.Committed", "V1");
		using MeasurementRecorder recorder = new(meter);

		await RunAsync(meter, WorkItem("@counter@k", state: "0", Signal("add", "1"), Signal("add", "2")), ct).ConfigureAwait(true);

		await recorder.WaitForAsync("workflow.engine.entity.batch.count", ct, ("workflow.entity.name", "counter"), ("workflow.outcome", "committed")).ConfigureAwait(true);
		Assert.Equal([1], recorder.Values("workflow.engine.entity.batch.count", ("workflow.entity.name", "counter"), ("workflow.outcome", "committed")));
		Assert.NotEmpty(recorder.Values("workflow.engine.entity.batch.duration", ("workflow.entity.name", "counter"), ("workflow.outcome", "committed")));

		// One per signal, not one per batch: an operator sizing a batch cap needs the operation rate, and a
		// counter that only ticked once per batch would report the same number however many were folded.
		Assert.Equal([1, 1], recorder.Values("workflow.engine.entity.operation.count", ("workflow.entity.name", "counter"), ("workflow.outcome", "completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_NeverTagsWithTheEntityKeyOrTheOperationName()
	{
		// The cardinality guard. Both of these are caller-chosen strings with no catalog to bound them.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EntityDispatcherTelemetryTests.Cardinality", "V1");
		using MeasurementRecorder recorder = new(meter);
		string key = Guid.NewGuid().ToString("N");

		await RunAsync(meter, WorkItem($"@counter@{key}", state: "0", Signal("add", "1")), ct).ConfigureAwait(true);

		await recorder.WaitForAsync("workflow.engine.entity.batch.count", ct, ("workflow.entity.name", "counter")).ConfigureAwait(true);

		Assert.DoesNotContain(key, recorder.AllTagValues(), StringComparer.Ordinal);
		Assert.DoesNotContain("add", recorder.AllTagValues(), StringComparer.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_FailedOperation_IsCountedSeparatelyFromACompletedOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EntityDispatcherTelemetryTests.Failed", "V1");
		using MeasurementRecorder recorder = new(meter);

		await RunAsync(meter, WorkItem("@counter@k", state: "0", Signal("nonsense", null)), ct).ConfigureAwait(true);

		await recorder.WaitForAsync("workflow.engine.entity.operation.count", ct, ("workflow.entity.name", "counter"), ("workflow.outcome", "failed")).ConfigureAwait(true);
		Assert.Empty(recorder.Values("workflow.engine.entity.operation.count", ("workflow.entity.name", "counter"), ("workflow.outcome", "completed")));

		// The batch still committed — a failing operation is not a failing batch.
		Assert.Equal([1], recorder.Values("workflow.engine.entity.batch.count", ("workflow.entity.name", "counter"), ("workflow.outcome", "committed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Parked_IsReportedAsParkedRatherThanCommitted()
	{
		// Parking consumes work without applying it, so it must be distinguishable from a healthy batch — it is
		// the one outcome an operator needs an alert on.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EntityDispatcherTelemetryTests.Parked", "V1");
		using MeasurementRecorder recorder = new(meter);

		// DequeueCount exceeding MaxDeliveryAttempts (10 by default, so 11 here): at or below that, an
		// unregistered name is retried rather than parked.
		WorkflowWorkItem workItem = WorkItem("@missing@k", state: null, Signal("add", "1"));
		workItem.DequeueCount = 11;

		await RunAsync(meter, workItem, ct, register: false).ConfigureAwait(true);

		await recorder.WaitForAsync("workflow.engine.entity.batch.count", ct, ("workflow.entity.name", "missing"), ("workflow.outcome", "parked")).ConfigureAwait(true);
		Assert.Empty(recorder.Values("workflow.engine.entity.batch.count", ("workflow.entity.name", "missing"), ("workflow.outcome", "committed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_StartsOneSpan_LinkedToEverySignalThatCarriedAContext()
	{
		// Links, not parents: signalling is fire-and-forget, so the sender did not wait for this batch. Nesting
		// would misreport the send as a synchronous call, and one long-lived entity would accumulate every
		// sender it ever heard from into a single unbounded trace.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EntityDispatcherTelemetryTests.Spans");
		using SpanRecorder spans = new(source);

		WorkflowMessage traced = Signal("add", "1");
		traced = new WorkflowMessage
		{
			Event = new EventRaisedRecord
			{
				EventId = -1,
				Name = "add",
				Input = "1",
				TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01",
			},
			Instance = traced.Instance,
		};

		await RunAsync(meter: null, WorkItem("@counter@k", state: "0", traced), ct, source: source).ConfigureAwait(true);

		// Polled, not read once: the batch checkpoints from INSIDE the span's scope, so the checkpoint the
		// test waits on completes while the activity is still running. Reading immediately would see nothing
		// and the assertion would be a coin flip.
		Activity activity = await spans.WaitForOneAsync(ct).ConfigureAwait(true);
		Assert.Equal("entity:counter", activity.OperationName);
		Assert.Equal(ActivityKind.Server, activity.Kind);
		Assert.Equal("committed", activity.GetTagItem("workflow.outcome"));
		Assert.Equal("@counter@k", activity.GetTagItem("workflow.instance_id"));

		ActivityLink link = Assert.Single(activity.Links);
		Assert.Equal("0af7651916cd43dd8448eb211c80319c", link.Context.TraceId.ToString());

		// A link, and therefore NOT a parent — the assertion that would fail if the batch were nested.
		Assert.Equal(default, activity.ParentSpanId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_OperationThrows_RecordsAnExceptionEventOnTheBatchSpan()
	{
		// A hand-rolled EntityDefinition that throws, rather than returning a declared FailureDetails —
		// EntityBase<TState> converts a throw into a reported failure itself, so this is the only path that
		// reaches ApplyAsync's own catch (the exception-recording gap, extended to EntityDispatcher:
		// StepDispatcher/WorkflowDispatcher already had it, this dispatcher's identical pattern did not).
		CancellationToken ct = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EntityDispatcherTelemetryTests.Exception");
		using SpanRecorder spans = new(source);

		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => new ThrowingEntity()));

		TaskCompletionSource committed = new();
		using EntityDispatcher dispatcher = new(
			"entities",
			FetchOnce(WorkItem("@counter@k", state: "0", Signal("add", "1"))),
			_ =>
			{
				committed.TrySetResult();
				return Task.CompletedTask;
			},
			catalog)
		{
			ActivitySource = source,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await committed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Activity activity = await spans.WaitForOneAsync(ct).ConfigureAwait(true);
		ActivityEvent exceptionEvent = Assert.Single(activity.Events, e => string.Equals(e.Name, "exception", StringComparison.Ordinal));
		Assert.Equal("boom", exceptionEvent.Tags.First(t => string.Equals(t.Key, "exception.message", StringComparison.Ordinal)).Value);
	}

	private static WorkflowInstanceId Instance => new() { InstanceId = "@counter@k", ExecutionId = "e-1" };

	private static WorkflowMessage Signal(string name, string? input)
		=> new() { Event = new EventRaisedRecord { EventId = -1, Name = name, Input = input }, Instance = Instance };

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static WorkflowWorkItem WorkItem(string instanceId, string? state, params WorkflowMessage[] messages)
	{
		WorkflowReplayState replayState = new();
		if (state is not null)
		{
			replayState.AddEvent(
				new ExecutionStartedRecord
				{
					EventId = -1,
					Name = "counter",
					Version = string.Empty,
					Input = state,
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
				},
				isNewEvent: false);
		}

		return new WorkflowWorkItem
		{
			InstanceId = instanceId,
			ExecutionId = "e-1",
			LockedUntilUtc = DateTime.MaxValue,
			ReplayState = replayState,
			NewMessages = [.. messages],
		};
	}

	private static async Task RunAsync(
		Meter? meter,
		WorkflowWorkItem workItem,
		CancellationToken cancellationToken,
		bool register = true,
		ActivitySource? source = null)
	{
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		if (register)
		{
			catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => new Counter()));
		}

		TaskCompletionSource committed = new();
		using EntityDispatcher dispatcher = new(
			"entities",
			FetchOnce(workItem),
			_ =>
			{
				committed.TrySetResult();
				return Task.CompletedTask;
			},
			catalog)
		{
			Meter = meter ?? WorkflowEngineMeter.Instance,
			ActivitySource = source ?? EngineTracing.Source,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		await committed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>An entity whose state is a bare integer, so the assertions are about telemetry rather than JSON.</summary>
	private sealed class Counter : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			int current = context.State is null ? 0 : int.Parse(context.State, System.Globalization.CultureInfo.InvariantCulture);

			return Task.FromResult(context.OperationName switch
			{
				"add" => new EntityOperationResult
				{
					State = (current + int.Parse(context.Input!, System.Globalization.CultureInfo.InvariantCulture))
						.ToString(System.Globalization.CultureInfo.InvariantCulture),
				},
				_ => new EntityOperationResult
				{
					State = context.State,
					FailureDetails = new FailureDetails("System.InvalidOperationException", "unknown operation"),
				},
			});
		}
	}

	/// <summary>An entity whose every operation throws, rather than returning a declared failure.</summary>
	private sealed class ThrowingEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context) => throw new InvalidOperationException("boom");
	}

	/// <summary>Records every measurement published to one meter.</summary>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener;
		private readonly List<(string Name, double Value, KeyValuePair<string, object?>[] Tags)> _measurements = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public MeasurementRecorder(Meter meter)
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, publishingListener) =>
				{
					if (ReferenceEquals(instrument.Meter, meter))
					{
						publishingListener.EnableMeasurementEvents(instrument);
					}
				},
			};

			_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
			_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
			_listener.Start();
		}

		public async Task WaitForAsync(string instrument, CancellationToken cancellationToken, params (string Key, string Value)[] tags)
		{
			DateTimeOffset deadline = DateTimeOffset.UtcNow + _assertionTimeout;
			while (DateTimeOffset.UtcNow < deadline)
			{
				if (Values(instrument, tags).Count > 0)
				{
					return;
				}

				await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(true);
			}

			Assert.Fail($"No measurement for '{instrument}' with tags [{string.Join(", ", tags.Select(t => $"{t.Key}={t.Value}"))}] arrived within {_assertionTimeout}.");
		}

		public IReadOnlyList<double> Values(string instrument, params (string Key, string Value)[] tags)
		{
			lock (_gate)
			{
				return [.. _measurements
					.Where(m => string.Equals(m.Name, instrument, StringComparison.Ordinal)
						&& tags.All(t => m.Tags.Any(actual => string.Equals(actual.Key, t.Key, StringComparison.Ordinal) && string.Equals(actual.Value as string, t.Value, StringComparison.Ordinal))))
					.Select(m => m.Value)];
			}
		}

		/// <summary>Gets every tag value seen on any measurement, for asserting that something is never tagged.</summary>
		public IReadOnlyList<string> AllTagValues()
		{
			lock (_gate)
			{
				return [.. _measurements.SelectMany(m => m.Tags).Select(t => t.Value as string).Where(v => v is not null).Select(v => v!)];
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

		private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
		{
			lock (_gate)
			{
				_measurements.Add((instrument.Name, value, tags.ToArray()));
			}
		}
	}

	/// <summary>Records every activity a single source completes.</summary>
	private sealed class SpanRecorder : IDisposable
	{
		private readonly ActivityListener _listener;
		private readonly List<Activity> _completed = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public SpanRecorder(ActivitySource source)
		{
			_listener = new ActivityListener
			{
				ShouldListenTo = candidate => ReferenceEquals(candidate, source),
				Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
				ActivityStopped = activity =>
				{
					lock (_gate)
					{
						_completed.Add(activity);
					}
				},
			};

			ActivitySource.AddActivityListener(_listener);
		}

		/// <summary>Waits until exactly one activity has been recorded, or fails the test.</summary>
		public async Task<Activity> WaitForOneAsync(CancellationToken cancellationToken)
		{
			DateTimeOffset deadline = DateTimeOffset.UtcNow + _assertionTimeout;
			while (DateTimeOffset.UtcNow < deadline)
			{
				IReadOnlyList<Activity> current = Completed;
				if (current.Count > 0)
				{
					return Assert.Single(current);
				}

				await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(true);
			}

			Assert.Fail($"No activity was recorded within {_assertionTimeout}.");
			return null!;
		}

		public IReadOnlyList<Activity> Completed
		{
			get
			{
				lock (_gate)
				{
					return [.. _completed];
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
}
