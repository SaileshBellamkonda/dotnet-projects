// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Collects the <see langword="long"/> measurements of every instrument whose meter has a given scope.
/// </summary>
internal sealed class MeasurementCollector : IDisposable
{
	private readonly MeterListener _listener = new();
	private readonly Lock _gate = new();
	private readonly List<(string Instrument, long Value)> _measurements = [];

	/// <summary>
	/// Starts listening.
	/// </summary>
	/// <param name="scope">The meter scope to listen to; use the <see cref="TestMeterFactory"/> the orchestration was built over.</param>
	public MeasurementCollector(object scope)
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, scope))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>(OnMeasurement);
		_listener.Start();
	}

	/// <summary>
	/// Gets the values recorded on one instrument, in order.
	/// </summary>
	/// <param name="instrumentName">The instrument name.</param>
	/// <returns>The recorded values.</returns>
	public long[] ValuesOf(string instrumentName)
	{
		lock (_gate)
		{
			return [.. _measurements.Where(m => m.Instrument == instrumentName).Select(static m => m.Value)];
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();

	private void OnMeasurement(Instrument instrument, long measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
	{
		lock (_gate)
		{
			_measurements.Add((instrument.Name, measurement));
		}
	}
}
