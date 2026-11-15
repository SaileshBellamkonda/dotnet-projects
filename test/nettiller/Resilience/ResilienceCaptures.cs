// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience;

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
	/// <param name="sampling">What the listener asks for: all data and recorded by default.</param>
	public SpanCapture(Func<Activity, bool> accepts, ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded)
	{
		ArgumentNullException.ThrowIfNull(accepts);

		_listener = new ActivityListener
		{
			ShouldListenTo = static source => string.Equals(source.Name, NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, StringComparison.Ordinal),
			Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
			SampleUsingParentId = (ref ActivityCreationOptions<string> _) => sampling,
			ActivityStopped = activity =>
			{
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
	/// <returns>The capture.</returns>
	public static SpanCapture ForHost(string host) =>
		new(activity => string.Equals(activity.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS) as string, host, StringComparison.Ordinal));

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
/// An <see cref="ILogger"/> that records the event id and the structured values of every message, so a test can judge what was logged and how it was tagged.
/// </summary>
internal sealed class EventLogger : ILogger
{
	private readonly Lock _gate = new();

	private readonly List<LoggedEvent> _events = [];

	private readonly HashSet<string> _categories = new(StringComparer.Ordinal);

	/// <summary>Gets the categories (the full names of the types) of the typed loggers that wrote to this logger.</summary>
	public IReadOnlyCollection<string> Categories
	{
		get
		{
			lock (_gate)
			{
				return [.. _categories];
			}
		}
	}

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

	/// <summary>Gets every message, exception and value joined, for "never logged" assertions.</summary>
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
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <summary>Notes the category of a typed logger that is about to write.</summary>
	/// <param name="category">The full name of the category type.</param>
	public void NoteCategory(string category)
	{
		lock (_gate)
		{
			_ = _categories.Add(category);
		}
	}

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
/// The logger of a type that the container hands out: it writes to one <see cref="EventLogger"/>, so a test reads what a client logged through <c>ILogger&lt;NetTillerClient&gt;</c>.
/// </summary>
/// <typeparam name="T">The category type.</typeparam>
/// <param name="inner">The recording logger.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
internal sealed class TypedEventLogger<T>(EventLogger inner) : ILogger<T>
{
	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => inner.BeginScope(state);

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		inner.NoteCategory(typeof(T).FullName!);
		inner.Log(logLevel, eventId, state, exception, formatter);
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
/// One measurement of an instrument under observation.
/// </summary>
/// <param name="Instrument">The instrument name.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Tags">The tags of the measurement.</param>
internal sealed record ObservedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary>
/// An <see cref="IMeterFactory"/> that creates private meters (like the default factory it returns the same meter for the same name and version) and observes every instrument on them, so a test sees only its own measurements even
/// when other tests run in parallel and publish to the process-wide meter.
/// </summary>
internal sealed class MeterCapture : IMeterFactory
{
	private readonly Lock _gate = new();

	private readonly Dictionary<(string Name, string? Version), Meter> _meters = [];

	private readonly List<ObservedMeasurement> _measurements = [];

	private readonly MeterListener _listener = new();

	/// <summary>Initializes a new instance of the <see cref="MeterCapture"/> class.</summary>
	public MeterCapture()
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, this))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.Start();
	}

	/// <summary>Gets the measurements of one instrument, in order.</summary>
	/// <param name="instrument">The instrument name.</param>
	/// <returns>The measurements.</returns>
	public IReadOnlyList<ObservedMeasurement> Of(string instrument)
	{
		lock (_gate)
		{
			return [.. _measurements.Where(measurement => string.Equals(measurement.Instrument, instrument, StringComparison.Ordinal))];
		}
	}

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		lock (_gate)
		{
			if (!_meters.TryGetValue((options.Name, options.Version), out Meter? meter))
			{
				meter = new Meter(new MeterOptions(options.Name) { Version = options.Version, Tags = options.Tags, Scope = this });
				_meters.Add((options.Name, options.Version), meter);
			}

			return meter;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_listener.Dispose();
		lock (_gate)
		{
			foreach (Meter meter in _meters.Values)
			{
				meter.Dispose();
			}

			_meters.Clear();
		}
	}

	private void Add(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		Dictionary<string, object?> copy = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, object?> tag in tags)
		{
			copy[tag.Key] = tag.Value;
		}

		lock (_gate)
		{
			_measurements.Add(new ObservedMeasurement(instrument, value, copy));
		}
	}
}

/// <summary>
/// The telemetry of a container built with <c>AddNetTiller</c> over a private meter factory, and the observer of the retry over it: what a test of the retry telemetry needs, and nothing of a client.
/// </summary>
internal sealed class TelemetryRig : IDisposable
{
	private readonly ServiceProvider _provider;

	/// <summary>Initializes a new instance of the <see cref="TelemetryRig"/> class.</summary>
	public TelemetryRig()
	{
		Meters = new MeterCapture();
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(Meters);
		_ = services.AddNetTillerWithDefaultDrivers();
		_provider = services.BuildServiceProvider();
		Telemetry = _provider.GetRequiredService<NetTillerTelemetry>();
	}

	/// <summary>Gets what the meters of the telemetry published.</summary>
	public MeterCapture Meters { get; }

	/// <summary>Gets the telemetry of the container, which owns the instruments of the engine.</summary>
	public NetTillerTelemetry Telemetry { get; }

	/// <summary>Creates the observer of the retry over the telemetry of the container.</summary>
	/// <param name="deviceType">The device type of the call.</param>
	/// <param name="span">The connect span of the call, or <see langword="null"/>.</param>
	/// <param name="logger">The logger of the Debug line, or <see langword="null"/>.</param>
	/// <returns>The observer.</returns>
	public ConnectRetryTelemetry Observer(string deviceType, Activity? span = null, ILogger? logger = null) => new(Telemetry, deviceType, span, logger);

	/// <inheritdoc/>
	public void Dispose()
	{
		_provider.Dispose();
		Meters.Dispose();
	}
}
