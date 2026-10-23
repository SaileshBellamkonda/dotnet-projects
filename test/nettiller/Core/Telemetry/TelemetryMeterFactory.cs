// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// An <see cref="IMeterFactory"/> for the telemetry tests: it creates private meters (like the default factory it returns the same meter for the same name and version), so a test observes only its own instruments even
/// when other tests run in parallel and publish to the process-wide meter.
/// </summary>
internal sealed class TelemetryMeterFactory : IMeterFactory
{
	private readonly Lock _gate = new();

	private readonly Dictionary<(string Name, string? Version), Meter> _meters = [];

	/// <summary>Gets the number of distinct meters created so far.</summary>
	public int MeterCount
	{
		get
		{
			lock (_gate)
			{
				return _meters.Count;
			}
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
		lock (_gate)
		{
			foreach (Meter meter in _meters.Values)
			{
				meter.Dispose();
			}

			_meters.Clear();
		}
	}
}

/// <summary>
/// One instrument that was published on a meter under observation.
/// </summary>
/// <param name="Name">The instrument name.</param>
/// <param name="Unit">The unit, or <see langword="null"/>.</param>
/// <param name="Description">The description, or <see langword="null"/>.</param>
/// <param name="Kind">The simple name of the instrument type, for example <c>Counter`1</c>.</param>
/// <param name="Instrument">The instrument.</param>
internal sealed record ObservedInstrument(string Name, string? Unit, string? Description, string Kind, Instrument Instrument);

/// <summary>
/// One measurement of an instrument under observation.
/// </summary>
/// <param name="Instrument">The instrument name.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Tags">The tags of the measurement.</param>
internal sealed record ObservedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary>
/// Observes every instrument of the meters a <see cref="TelemetryMeterFactory"/> (or the process-wide meter of a name) created, and records what is published and measured.
/// </summary>
internal sealed class MeterObservation : IDisposable
{
	private readonly MeterListener _listener = new();

	private readonly Lock _gate = new();

	private readonly List<ObservedInstrument> _instruments = [];

	private readonly List<ObservedMeasurement> _measurements = [];

	/// <summary>Initializes a new instance of the <see cref="MeterObservation"/> class.</summary>
	/// <param name="accepts">Decides which meters are observed.</param>
	public MeterObservation(Func<Meter, bool> accepts)
	{
		ArgumentNullException.ThrowIfNull(accepts);

		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (!accepts(instrument.Meter))
			{
				return;
			}

			lock (_gate)
			{
				_instruments.Add(new ObservedInstrument(instrument.Name, instrument.Unit, instrument.Description, instrument.GetType().Name, instrument));
			}

			listener.EnableMeasurementEvents(instrument);
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.Start();
	}

	/// <summary>Creates an observation of the meters created by a factory.</summary>
	/// <param name="factory">The factory.</param>
	/// <returns>The observation.</returns>
	public static MeterObservation Of(TelemetryMeterFactory factory) => new(meter => ReferenceEquals(meter.Scope, factory));

	/// <summary>Gets a snapshot of the instruments published so far.</summary>
	public IReadOnlyList<ObservedInstrument> Instruments
	{
		get
		{
			lock (_gate)
			{
				return [.. _instruments];
			}
		}
	}

	/// <summary>Gets a snapshot of the measurements, in order.</summary>
	public IReadOnlyList<ObservedMeasurement> Measurements
	{
		get
		{
			lock (_gate)
			{
				return [.. _measurements];
			}
		}
	}

	/// <summary>Gets the measurements of one instrument.</summary>
	/// <param name="instrument">The instrument name.</param>
	/// <returns>The measurements, in order.</returns>
	public IReadOnlyList<ObservedMeasurement> Of(string instrument) =>
		[.. Measurements.Where(measurement => string.Equals(measurement.Instrument, instrument, StringComparison.Ordinal))];

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();

	private void Add(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		Dictionary<string, object?> copy = [];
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
