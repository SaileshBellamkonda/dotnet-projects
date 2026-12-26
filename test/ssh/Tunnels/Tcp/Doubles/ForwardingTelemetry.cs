// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>Records the spans and measurements of TCP forwarding while it lasts, whichever forwarding makes them.</summary>
internal sealed class ForwardingTelemetry : IDisposable
{
	private const string NAME = "GoldBull.Ssh.Tunnels.Tcp";

	private readonly ConcurrentQueue<string> _spans = new();
	private readonly ConcurrentQueue<string> _instruments = new();
	private readonly ConcurrentQueue<string> _values = new();
	private readonly ActivityListener _activities;
	private readonly MeterListener _meters = new();

	public ForwardingTelemetry()
	{
		_activities = new ActivityListener
		{
			ShouldListenTo = static source => source.Name == NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
			ActivityStarted = span => _spans.Enqueue(span.OperationName),
			ActivityStopped = span => Keep(span.TagObjects),
		};
		ActivitySource.AddActivityListener(_activities);
		_meters.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name == NAME)
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
		{
			_instruments.Enqueue(instrument.Name);
			Keep(tags.ToArray());
		});
		_meters.Start();
	}

	public IReadOnlyCollection<string> Spans => [.. _spans];

	public IReadOnlyCollection<string> Instruments => [.. _instruments];

	/// <summary>Gets the value of every tag.</summary>
	public IReadOnlyCollection<string> Values => [.. _values];

	public void Dispose()
	{
		_meters.Dispose();
		_activities.Dispose();
	}

	private void Keep(IEnumerable<KeyValuePair<string, object?>> tags)
	{
		foreach ((_, object? value) in tags)
		{
			_values.Enqueue(value?.ToString() ?? string.Empty);
		}
	}
}
