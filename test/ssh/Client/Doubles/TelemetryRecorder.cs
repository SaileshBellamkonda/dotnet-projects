// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// Keeps the activities and measurements of the client that belong to the test that made it, so that tests running
/// beside it do not add to them.
/// </summary>
internal sealed class TelemetryRecorder : IDisposable
{
	private const string NAME = "GoldBull.Ssh.Client";

	private readonly Activity _root;
	private readonly ActivityListener _activities;
	private readonly MeterListener _meters = new();

	public TelemetryRecorder()
	{
		_root = new Activity("test");
		_root.Start();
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
		_meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, tags));
		_meters.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Record(instrument, tags));
		_meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, tags));
		_meters.Start();
	}

	/// <summary>Gets the name, tags and events of every activity, as text.</summary>
	public ConcurrentQueue<string> Activities { get; } = new();

	/// <summary>Gets the instrument name and tags of every measurement, as text.</summary>
	public ConcurrentQueue<string> Measurements { get; } = new();

	public void Dispose()
	{
		_meters.Dispose();
		_activities.Dispose();
		_root.Dispose();
	}

	private static string Text(IEnumerable<KeyValuePair<string, object?>> tags) =>
		string.Join(';', tags.Select(static tag => string.Create(CultureInfo.InvariantCulture, $"{tag.Key}={tag.Value}")));

	private void Record(Activity activity)
	{
		if (activity.RootId != _root.RootId)
		{
			return;
		}

		IEnumerable<string> events = activity.Events.Select(static entry => $"{entry.Name}({Text(entry.Tags)})");
		Activities.Enqueue($"{activity.OperationName} {activity.DisplayName} {activity.StatusDescription} {Text(activity.TagObjects)} {string.Join(' ', events)}");
	}

	private void Record(Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		if (Activity.Current?.RootId == _root.RootId)
		{
			Measurements.Enqueue($"{instrument.Name} {Text(tags.ToArray())}");
		}
	}
}
