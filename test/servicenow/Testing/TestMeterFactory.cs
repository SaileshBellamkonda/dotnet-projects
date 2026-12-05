// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.ServiceNow.Testing;

/// <summary>
/// An <see cref="IMeterFactory"/> that records the meters it creates and adds up what their counters report, so a test sees only its own
/// instruments and not the process-wide shared meter.
/// </summary>
public sealed class TestMeterFactory : IMeterFactory
{
	private readonly List<Meter> _meters = [];

	private readonly Dictionary<string, long> _totals = [];

	private readonly Lock _sync = new();

	private MeterListener? _listener;

	/// <summary>
	/// Gets the total reported so far for an instrument.
	/// </summary>
	/// <param name="instrument">The instrument name.</param>
	/// <returns>The sum of the measurements, or 0 when there were none.</returns>
	public long Total(string instrument)
	{
		lock (_sync)
		{
			return _totals.GetValueOrDefault(instrument);
		}
	}

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		Meter meter = new(options.Name, options.Version, options.Tags, this);
		lock (_sync)
		{
			_meters.Add(meter);
			if (_listener is null)
			{
				_listener = new MeterListener
				{
					InstrumentPublished = (instrument, listener) =>
					{
						if (instrument.Meter.Scope == this)
						{
							listener.EnableMeasurementEvents(instrument);
						}
					},
				};
				_listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
				{
					lock (_sync)
					{
						_totals[instrument.Name] = _totals.GetValueOrDefault(instrument.Name) + measurement;
					}
				});
				_listener.Start();
			}
		}

		return meter;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_listener?.Dispose();
		foreach (Meter meter in _meters)
		{
			meter.Dispose();
		}
	}
}
