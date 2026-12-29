// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Sums what the instruments of the meters it creates record, and no other meter's.</summary>
internal sealed class CountingMeterFactory : IMeterFactory
{
	private readonly ConcurrentDictionary<string, long> _totals = new(StringComparer.Ordinal);
	private readonly List<Meter> _meters = [];
	private readonly MeterListener _listener = new();

	public CountingMeterFactory()
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, this))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => _totals.AddOrUpdate(instrument.Name, value, (_, total) => total + value));
		_listener.Start();
	}

	public long Total(string instrument) => _totals.GetValueOrDefault(instrument);

	public Meter Create(MeterOptions options)
	{
		Meter meter = new(options.Name, options.Version, options.Tags, scope: this);
		_meters.Add(meter);
		return meter;
	}

	public void Dispose()
	{
		_listener.Dispose();
		foreach (Meter meter in _meters)
		{
			meter.Dispose();
		}
	}
}
