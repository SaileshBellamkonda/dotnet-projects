// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IMeterFactory"/> that creates private meters, so a test observes only its own instruments even when
/// other tests run in parallel and publish to the shared meter.
/// </summary>
internal sealed class TestMeterFactory : IMeterFactory
{
	private readonly List<Meter> _meters = [];

	/// <summary>Gets the meters created so far.</summary>
	public IReadOnlyList<Meter> Meters => _meters;

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		Meter meter = new(options);
		_meters.Add(meter);
		return meter;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Meter meter in _meters)
		{
			meter.Dispose();
		}
	}
}

/// <summary>
/// One measurement captured by <see cref="MeasurementRecorder"/>.
/// </summary>
/// <param name="Instrument">The instrument name.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Tags">The tags of the measurement.</param>
internal sealed record CapturedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary>
/// Records every measurement of the instruments of one meter.
/// </summary>
internal sealed class MeasurementRecorder : IDisposable
{
	private readonly MeterListener _listener = new();

	private readonly List<CapturedMeasurement> _measurements = [];

	private readonly Lock _sync = new();

	/// <summary>Initializes a new instance of the <see cref="MeasurementRecorder"/> class.</summary>
	/// <param name="meter">The only meter whose instruments are recorded.</param>
	public MeasurementRecorder(Meter meter)
	{
		ArgumentNullException.ThrowIfNull(meter);

		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter, meter))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument.Name, value, tags));
		_listener.Start();
	}

	/// <summary>Gets a snapshot of the measurements, in order.</summary>
	public IReadOnlyList<CapturedMeasurement> Measurements
	{
		get
		{
			lock (_sync)
			{
				return [.. _measurements];
			}
		}
	}

	/// <summary>Gets the measurements of one instrument.</summary>
	/// <param name="instrument">The instrument name.</param>
	/// <returns>The measurements, in order.</returns>
	public IReadOnlyList<CapturedMeasurement> Of(string instrument) =>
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

		lock (_sync)
		{
			_measurements.Add(new CapturedMeasurement(instrument, value, copy));
		}
	}
}
