// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.DTFx.Testing;

/// <summary>
/// Collects the <see langword="long"/> measurements of every instrument whose meter has a given scope, together with the number of tags each measurement carried.
/// </summary>
public sealed class MeasurementCollector : IDisposable
{
	private readonly MeterListener _listener = new();
	private readonly Lock _gate = new();
	private readonly List<Measurement> _measurements = [];
	private readonly HashSet<string> _instrumentNames = [];

	/// <summary>
	/// Starts listening.
	/// </summary>
	/// <param name="scope">The meter scope to listen to; use the <see cref="TestMeterFactory"/> the activities were built over, or pass a predicate with the other constructor to pick meters by reference.</param>
	public MeasurementCollector(object scope)
		: this(meter => ReferenceEquals(meter.Scope, scope))
	{
	}

	/// <summary>
	/// Starts listening.
	/// </summary>
	/// <param name="meterFilter">Selects the meters to listen to.</param>
	public MeasurementCollector(Func<Meter, bool> meterFilter)
	{
		ArgumentNullException.ThrowIfNull(meterFilter);

		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (meterFilter(instrument.Meter))
			{
				lock (_gate)
				{
					_instrumentNames.Add(instrument.Name);
				}

				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>(OnMeasurement);
		_listener.Start();
	}

	/// <summary>Gets the names of the instruments published so far.</summary>
	public IReadOnlyCollection<string> InstrumentNames
	{
		get
		{
			lock (_gate)
			{
				return [.. _instrumentNames];
			}
		}
	}

	/// <summary>Gets every measurement received so far, in order.</summary>
	public IReadOnlyList<Measurement> Measurements
	{
		get
		{
			lock (_gate)
			{
				return [.. _measurements];
			}
		}
	}

	/// <summary>
	/// Gets the values recorded on one instrument, in order.
	/// </summary>
	/// <param name="instrumentName">The instrument name.</param>
	/// <returns>The recorded values.</returns>
	public long[] ValuesOf(string instrumentName)
		=> [.. Measurements.Where(m => m.InstrumentName == instrumentName).Select(static m => m.Value)];

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();

	private void OnMeasurement(Instrument instrument, long measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
	{
		lock (_gate)
		{
			_measurements.Add(new Measurement(instrument.Name, measurement, tags.Length));
		}
	}

	/// <summary>
	/// One recorded measurement.
	/// </summary>
	/// <param name="InstrumentName">The instrument that recorded it.</param>
	/// <param name="Value">The recorded value.</param>
	/// <param name="TagCount">The number of tags it carried.</param>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The record exists only as an entry of this collector and is named through it.")]
	public sealed record Measurement(string InstrumentName, long Value, int TagCount);
}
