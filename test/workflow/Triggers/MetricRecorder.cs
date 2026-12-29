// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Triggers;

/// <summary>The meter factory of one host, which keeps what its counters counted, apart from the other tests.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the container of the test host.")]
internal sealed class MetricRecorder : IMeterFactory
{
	private readonly ConcurrentQueue<(string Meter, string Instrument, string Tags)> _counted = new();
	private readonly List<Meter> _meters = [];
	private readonly MeterListener _listener = new();

	public MetricRecorder()
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, this))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
		{
			string text = string.Join(',', tags.ToArray().Select(static tag => $"{tag.Key}={tag.Value}"));
			for (long count = 0; count < value; count++)
			{
				_counted.Enqueue((instrument.Meter.Name, instrument.Name, text));
			}
		});
		_listener.Start();
	}

	/// <summary>Gets the meters the instruments were counted on.</summary>
	public IEnumerable<string> Meters => _counted.Select(static entry => entry.Meter).Distinct(StringComparer.Ordinal);

	/// <summary>Gets the tags of every count of one instrument, one entry for each, in order.</summary>
	/// <param name="instrument">The instrument.</param>
	/// <returns>The tags as <c>key=value</c> pairs.</returns>
	public IReadOnlyList<string> Of(string instrument)
		=> [.. _counted.Where(entry => entry.Instrument == instrument).Select(static entry => entry.Tags)];

	public Meter Create(MeterOptions options)
	{
		options.Scope = this;
		Meter meter = new(options);
		lock (_meters)
		{
			_meters.Add(meter);
		}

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
