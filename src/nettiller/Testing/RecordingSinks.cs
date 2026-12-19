// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Recording implementations of the seams that see an operation: an audit sink, a transcript sink, a logger, listeners of the spans and measurements of the library, and a command policy, an approval hook, a write gate and a
/// connection guard that note every call and can be told to refuse or throw.
/// </summary>
/// <remarks>
/// <para>
/// Register the seams with the governance and observability verbs, and dispose the sinks to stop listening. A span has no scope, so every span of the library in the process is recorded: a test picks its own by an attribute such as
/// the host. Measurements are limited to the meters of the scope that is passed in.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class RecordingSinks : IDisposable
{
	/// <summary>The reason code of a refusal.</summary>
	public const string DENIED_CODE = "recording.denied";

	/// <summary>The reason code that asks for approval, and that the hook approves.</summary>
	public const string APPROVAL_CODE = "recording.approval";

	private readonly Recorder<AuditEvent> _audit = new();

	private readonly Recorder<TranscriptEntry> _transcript = new();

	private readonly Recorder<RecordedLogEntry> _logs = new();

	private readonly Recorder<RecordedActivity> _activities = new();

	private readonly Recorder<RecordedMeasurement> _measurements = new();

	private readonly Recorder<TranscriptSessionInfo> _sessions = new();

	private readonly Recorder<RecordedPolicyCall> _policyCalls = new();

	private readonly Recorder<DeviceOperationContext> _approvalCalls = new();

	private readonly Recorder<WriteGateRequest> _gateCalls = new();

	private readonly Recorder<ConnectionAttempt> _guardCalls = new();

	private readonly Recorder<ConnectionAttemptOutcome> _guardOutcomes = new();

	private readonly ActivityListener _activityListener;

	private readonly MeterListener _meterListener = new();

	/// <summary>Initializes a new instance of the <see cref="RecordingSinks"/> class and starts listening.</summary>
	/// <param name="meterScope">The scope of the meters to record, such as the meter factory of the host, or <see langword="null"/> for every meter of the library.</param>
	public RecordingSinks(object? meterScope = null)
	{
		Seams seams = new(this);
		Audit = seams;
		Transcripts = seams;
		Logging = seams;
		Policy = seams;
		Approval = seams;
		WriteGate = seams;
		Guard = seams;

		_activityListener = new ActivityListener
		{
			ShouldListenTo = static source => string.Equals(source.Name, NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, StringComparison.Ordinal),
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _activities.Add(new RecordedActivity(activity.OperationName, activity.TagObjects.ToDictionary(StringComparer.Ordinal))),
		};
		ActivitySource.AddActivityListener(_activityListener);

		_meterListener.InstrumentPublished = (instrument, listener) =>
		{
			if (string.Equals(instrument.Meter.Name, NetTillerTelemetryNames.METER_NAME, StringComparison.Ordinal) && (meterScope is null || ReferenceEquals(instrument.Meter.Scope, meterScope)))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Measure(instrument, value, tags));
		_meterListener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Measure(instrument, value, tags));
		_meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Measure(instrument, value, tags));
		_meterListener.Start();
	}

	/// <summary>Gets or sets what the command policy answers.</summary>
	public RecordingVerdict PolicyVerdict { get; set; }

	/// <summary>Gets or sets what the approval hook answers.</summary>
	public RecordingVerdict ApprovalVerdict { get; set; }

	/// <summary>Gets or sets what the write gate answers.</summary>
	public RecordingVerdict GateVerdict { get; set; }

	/// <summary>Gets or sets what the connection guard answers.</summary>
	public RecordingVerdict GuardVerdict { get; set; }

	/// <summary>Gets or sets a value indicating whether the audit sink fails instead of recording.</summary>
	public bool AuditFails { get; set; }

	/// <summary>Gets the audit sink.</summary>
	public IAuditSink Audit { get; }

	/// <summary>Gets the transcript sink.</summary>
	public ISessionTranscriptSink Transcripts { get; }

	/// <summary>Gets the logger provider.</summary>
	public ILoggerProvider Logging { get; }

	/// <summary>Gets the command policy.</summary>
	public ICommandPolicy Policy { get; }

	/// <summary>Gets the approval hook.</summary>
	public IApprovalHook Approval { get; }

	/// <summary>Gets the write gate.</summary>
	public ISessionWriteGate WriteGate { get; }

	/// <summary>Gets the connection guard.</summary>
	public IConnectionGuard Guard { get; }

	/// <summary>Gets the recorded audit events, in order.</summary>
	public IReadOnlyList<AuditEvent> AuditEvents => _audit.Snapshot;

	/// <summary>Gets the recorded transcript entries, in order.</summary>
	public IReadOnlyList<TranscriptEntry> TranscriptEntries => _transcript.Snapshot;

	/// <summary>Gets the sessions that a transcript was opened for, in order.</summary>
	public IReadOnlyList<TranscriptSessionInfo> TranscriptSessions => _sessions.Snapshot;

	/// <summary>Gets the recorded log entries, in order.</summary>
	public IReadOnlyList<RecordedLogEntry> LogEntries => _logs.Snapshot;

	/// <summary>Gets the recorded spans, in the order they ended.</summary>
	public IReadOnlyList<RecordedActivity> Activities => _activities.Snapshot;

	/// <summary>Gets the recorded measurements, in order.</summary>
	public IReadOnlyList<RecordedMeasurement> Measurements => _measurements.Snapshot;

	/// <summary>Gets the calls of the command policy.</summary>
	public IReadOnlyList<RecordedPolicyCall> PolicyCalls => _policyCalls.Snapshot;

	/// <summary>Gets the operations that the approval hook was asked about.</summary>
	public IReadOnlyList<DeviceOperationContext> ApprovalCalls => _approvalCalls.Snapshot;

	/// <summary>Gets the requests of the write gate.</summary>
	public IReadOnlyList<WriteGateRequest> GateCalls => _gateCalls.Snapshot;

	/// <summary>Gets the attempts that the connection guard was asked about.</summary>
	public IReadOnlyList<ConnectionAttempt> GuardCalls => _guardCalls.Snapshot;

	/// <summary>Gets how the attempts ended, as the connection guard was told.</summary>
	public IReadOnlyList<ConnectionAttemptOutcome> GuardOutcomes => _guardOutcomes.Snapshot;

	/// <summary>Stops listening to spans and measurements.</summary>
	public void Dispose()
	{
		_activityListener.Dispose();
		_meterListener.Dispose();
	}

	private void Measure(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
		_measurements.Add(new RecordedMeasurement(instrument.Name, value, tags.ToArray().ToDictionary(StringComparer.Ordinal)));

	private static CommandPolicyDecision Decide(RecordingVerdict verdict) => verdict switch
	{
		RecordingVerdict.Allow => CommandPolicyDecision.Allow(),
		RecordingVerdict.Deny => CommandPolicyDecision.Deny(DENIED_CODE),
		RecordingVerdict.RequireApproval => CommandPolicyDecision.RequireApproval(APPROVAL_CODE),
		_ => throw Broken(),
	};

	private static InvalidOperationException Broken() => new("The recording seam was told to fail.");

	private sealed class Recorder<T>
	{
		private readonly Lock _state = new();

		private readonly List<T> _items = [];

		public IReadOnlyList<T> Snapshot
		{
			get
			{
				lock (_state)
				{
					return [.. _items];
				}
			}
		}

		public void Add(T item)
		{
			lock (_state)
			{
				_items.Add(item);
			}
		}
	}

	private sealed class Seams(RecordingSinks owner) : IAuditSink, ISessionTranscriptSink, ISessionTranscript, ILoggerProvider, ICommandPolicy, IApprovalHook, ISessionWriteGate, IConnectionGuard
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			if (owner.AuditFails)
			{
				throw Broken();
			}

			owner._audit.Add(auditEvent);
			return ValueTask.CompletedTask;
		}

		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
		{
			owner._sessions.Add(session);
			return ValueTask.FromResult<ISessionTranscript>(this);
		}

		public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
		{
			owner._transcript.Add(entry);
			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		public void Dispose()
		{
			// The logger provider holds nothing of its own; the listeners end with the sinks.
		}

		public ILogger CreateLogger(string categoryName) => new CapturingLogger(owner, categoryName);

		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
		{
			owner._policyCalls.Add(new RecordedPolicyCall(context, [.. commands]));
			return Decide(owner.PolicyVerdict);
		}

		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
		{
			owner._approvalCalls.Add(context);
			return owner.ApprovalVerdict switch
			{
				RecordingVerdict.Allow => ValueTask.FromResult(ApprovalDecision.Approve([APPROVAL_CODE])),
				RecordingVerdict.Throw => throw Broken(),
				_ => ValueTask.FromResult(ApprovalDecision.Deny(DENIED_CODE)),
			};
		}

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			owner._gateCalls.Add(request);
			return ValueTask.FromResult(Decide(owner.GateVerdict));
		}

		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			owner._guardCalls.Add(attempt);
			return owner.GuardVerdict switch
			{
				RecordingVerdict.Allow => ValueTask.FromResult(ConnectionGuardDecision.Allow()),
				RecordingVerdict.Throw => throw Broken(),
				_ => ValueTask.FromResult(ConnectionGuardDecision.Deny(DENIED_CODE)),
			};
		}

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			owner._guardOutcomes.Add(outcome);
			return ValueTask.CompletedTask;
		}
	}

	private sealed class CapturingLogger(RecordingSinks owner, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);

			// The message of an exception can quote what the device sent, so only its type is kept.
			string text = exception is null ? formatter(state, exception) : $"{formatter(state, exception)} ({exception.GetType().Name})";
			owner._logs.Add(new RecordedLogEntry(category, logLevel, eventId.Id, text));
		}
	}
}
