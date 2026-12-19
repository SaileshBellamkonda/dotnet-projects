// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Http;

/// <summary>
/// Records the measurements of the <c>GoldBull.Http</c> meter that the current test makes, and no others: tests run in parallel
/// and share the meter. The name is written out, so that a renamed one fails here.
/// </summary>
internal sealed class MeasurementRecorder : IDisposable
{
	// Follows the asynchronous flow of the test, which is the flow that records.
	private static readonly AsyncLocal<MeasurementRecorder?> _current = new();

	private readonly MeterListener _listener = new();
	private readonly ConcurrentQueue<(string Instrument, double Value, Dictionary<string, object?> Tags)> _measurements = new();

	public MeasurementRecorder()
	{
		_current.Value = this;
		_listener.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name == "GoldBull.Http")
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
		_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
		_listener.Start();
	}

	/// <summary>Gets every tag value recorded, as text.</summary>
	public IEnumerable<string> TagValues => _measurements.SelectMany(static m => m.Tags.Values).Select(static value => value?.ToString() ?? string.Empty);

	/// <summary>Adds up a counter for one value of a tag.</summary>
	public double Sum(string instrument, string tag, string value)
		=> _measurements.Where(m => m.Instrument == instrument && Equals(m.Tags.GetValueOrDefault(tag), value)).Sum(static m => m.Value);

	/// <summary>Counts the measurements of an instrument with one value of a tag.</summary>
	public int Count(string instrument, string tag, string value)
		=> _measurements.Count(m => m.Instrument == instrument && Equals(m.Tags.GetValueOrDefault(tag), value));

	/// <summary>Counts the measurements of an instrument.</summary>
	public int DurationCount(string instrument) => _measurements.Count(m => m.Instrument == instrument);

	public void Dispose() => _listener.Dispose();

	private void Record(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		if (_current.Value == this)
		{
			_measurements.Enqueue((instrument, value, new Dictionary<string, object?>(tags.ToArray(), StringComparer.Ordinal)));
		}
	}
}
