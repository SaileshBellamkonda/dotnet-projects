// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>Keeps the activities and measurements of the server library.</summary>
internal sealed class TelemetryRecorder : IDisposable
{
	private const string NAME = "GoldBull.Ssh.Server";

	private readonly ActivityListener _activities;
	private readonly MeterListener _meters = new();

	public TelemetryRecorder()
	{
		_activities = new ActivityListener
		{
			ShouldListenTo = static source => source.Name == NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = Record,
		};
		ActivitySource.AddActivityListener(_activities);
		_meters.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name == NAME)
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
		_meters.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Record(instrument, value, tags));
		_meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
		_meters.Start();
	}

	/// <summary>Gets the name, status, tags and events of every activity that has ended, as text.</summary>
	public ConcurrentQueue<string> Activities { get; } = new();

	/// <summary>Gets the instrument name and tags of every measurement, as text.</summary>
	public ConcurrentQueue<string> Measurements { get; } = new();

	/// <summary>Gets every measurement with its value, by the name of its instrument.</summary>
	public ConcurrentQueue<(string Instrument, double Value)> Values { get; } = new();

	/// <summary>Gets every activity that has ended.</summary>
	public ConcurrentQueue<Activity> Stopped { get; } = new();

	/// <summary>Gets the value of every tag of every measurement.</summary>
	public ConcurrentQueue<string> MeasurementTagValues { get; } = new();

	public int Count => Activities.Count + Measurements.Count;

	public void Dispose()
	{
		_meters.Dispose();
		_activities.Dispose();
	}

	private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

	private static string Render(IEnumerable<KeyValuePair<string, object?>> tags) =>
		string.Join(' ', tags.Select(static tag => $"{tag.Key}={Text(tag.Value)}"));

	private void Record(Activity activity)
	{
		Stopped.Enqueue(activity);
		string events = string.Join(' ', activity.Events.Select(static raised => $"{raised.Name} {Render(raised.Tags)}"));
		Activities.Enqueue($"{activity.DisplayName} {activity.StatusDescription} {Render(activity.TagObjects)} {Render(activity.Baggage.Select(static item => new KeyValuePair<string, object?>(item.Key, item.Value)))} {events}");
	}

	private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		Values.Enqueue((instrument.Name, value));
		KeyValuePair<string, object?>[] copy = [.. tags];

		foreach (KeyValuePair<string, object?> tag in copy)
		{
			MeasurementTagValues.Enqueue(Text(tag.Value));
		}

		// What a network process measured is marked so; the tests of one process and of two read the rest alike.
		Measurements.Enqueue($"{instrument.Name} {Render(copy.Where(static tag => tag.Key != "ssh.reported"))}");
	}
}
