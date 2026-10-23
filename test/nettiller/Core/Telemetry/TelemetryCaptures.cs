// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Listens to the NetTiller activity source and keeps the spans that a predicate accepts once they stop. The listener is process-wide, so a test accepts only its own spans (by a host name that no other test uses).
/// </summary>
internal sealed class SpanCapture : IDisposable
{
	private readonly ActivityListener _listener;

	private readonly Lock _gate = new();

	private readonly List<Activity> _stopped = [];

	/// <summary>Initializes a new instance of the <see cref="SpanCapture"/> class.</summary>
	/// <param name="accepts">Decides which stopped spans are kept; it sees the tags the span ended with.</param>
	/// <param name="sampling">What the listener asks for: <see cref="ActivitySamplingResult.AllDataAndRecorded"/> by default.</param>
	/// <param name="onStopped">An action run when any NetTiller span stops, for the tests of a listener that throws.</param>
	public SpanCapture(Func<Activity, bool> accepts, ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded, Action<Activity>? onStopped = null)
	{
		ArgumentNullException.ThrowIfNull(accepts);

		_listener = new ActivityListener
		{
			ShouldListenTo = static source => string.Equals(source.Name, NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, StringComparison.Ordinal),
			Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
			SampleUsingParentId = (ref ActivityCreationOptions<string> _) => sampling,
			ActivityStopped = activity =>
			{
				onStopped?.Invoke(activity);
				if (accepts(activity))
				{
					lock (_gate)
					{
						_stopped.Add(activity);
					}
				}
			},
		};
		ActivitySource.AddActivityListener(_listener);
	}

	/// <summary>Creates a capture of the spans whose <c>server.address</c> is a host.</summary>
	/// <param name="host">The host a test made up.</param>
	/// <param name="sampling">What the listener asks for.</param>
	/// <returns>The capture.</returns>
	public static SpanCapture ForHost(string host, ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded) =>
		new(activity => string.Equals(activity.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS) as string, host, StringComparison.Ordinal), sampling);

	/// <summary>Gets a snapshot of the spans kept, in the order they stopped.</summary>
	public IReadOnlyList<Activity> Spans
	{
		get
		{
			lock (_gate)
			{
				return [.. _stopped];
			}
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();
}

/// <summary>
/// One entry recorded by <see cref="EventLogger"/>.
/// </summary>
/// <param name="Level">The level.</param>
/// <param name="EventId">The event id.</param>
/// <param name="EventName">The event name.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="State">The structured values of the message.</param>
/// <param name="Exception">The exception that was passed, if any.</param>
internal sealed record LoggedEvent(LogLevel Level, int EventId, string? EventName, string Message, IReadOnlyDictionary<string, object?> State, Exception? Exception);

/// <summary>
/// An <see cref="ILogger"/> that records the event id, the structured values and the scopes of every message, so a test can judge what was logged and how it was tagged.
/// </summary>
internal sealed class EventLogger : ILogger
{
	private readonly Lock _gate = new();

	private readonly List<LoggedEvent> _events = [];

	private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

	/// <summary>Gets a snapshot of the recorded entries, in order.</summary>
	public IReadOnlyList<LoggedEvent> Events
	{
		get
		{
			lock (_gate)
			{
				return [.. _events];
			}
		}
	}

	/// <summary>Gets a snapshot of the scopes that were begun, in order.</summary>
	public IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes
	{
		get
		{
			lock (_gate)
			{
				return [.. _scopes];
			}
		}
	}

	/// <summary>Gets every message and exception joined, for "never logged" assertions.</summary>
	public string AllText
	{
		get
		{
			lock (_gate)
			{
				return string.Join('\n', _events.Select(static e => e.Message + e.Exception + string.Join(';', e.State.Select(static pair => $"{pair.Key}={pair.Value}"))));
			}
		}
	}

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
		{
			lock (_gate)
			{
				_scopes.Add(pairs.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));
			}
		}

		return null;
	}

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		Dictionary<string, object?> values = new(StringComparer.Ordinal);
		if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
		{
			foreach (KeyValuePair<string, object?> pair in pairs)
			{
				values[pair.Key] = pair.Value;
			}
		}

		lock (_gate)
		{
			_events.Add(new LoggedEvent(logLevel, eventId.Id, eventId.Name, formatter(state, exception), values, exception));
		}
	}
}

/// <summary>
/// An <see cref="ILogger"/> that throws from every member, for the tests that prove telemetry never fails the operation it observes. It counts the calls it got to write a message, so a test can show that the logger was reached.
/// </summary>
internal sealed class ThrowingLogger : ILogger
{
	private int _logCalls;

	/// <summary>Gets how many times the logger was asked to write a message.</summary>
	public int LogCalls => Volatile.Read(ref _logCalls);

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => throw new InvalidOperationException("The logger is broken.");

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		_ = Interlocked.Increment(ref _logCalls);
		throw new InvalidOperationException("The logger is broken.");
	}
}

/// <summary>
/// An <see cref="ILogger"/> that counts the scopes that were begun and the ones that were disposed.
/// </summary>
internal sealed class ScopeTrackingLogger : ILogger
{
	private int _begun;

	private int _ended;

	/// <summary>Gets the number of scopes begun.</summary>
	public int Begun => Volatile.Read(ref _begun);

	/// <summary>Gets the number of scopes disposed.</summary>
	public int Ended => Volatile.Read(ref _ended);

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		_ = Interlocked.Increment(ref _begun);
		return new Ender(this);
	}

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
	}

	private sealed class Ender(ScopeTrackingLogger owner) : IDisposable
	{
		public void Dispose() => Interlocked.Increment(ref owner._ended);
	}
}

