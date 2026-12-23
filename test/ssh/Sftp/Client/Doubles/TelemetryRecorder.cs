// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;

namespace GoldBull.Ssh.Sftp.Client.Tests.Doubles;

/// <summary>
/// Keeps the activities and measurements of the SFTP client that belong to the test that made it, so that tests running
/// beside it do not add to them.
/// </summary>
internal sealed class TelemetryRecorder : IDisposable
{
	private const string NAME = "GoldBull.Ssh.Sftp.Client";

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
			ActivityStopped = activity =>
			{
				if (activity.RootId == _root.RootId)
				{
					Stopped.Enqueue(activity);
				}
			},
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
		_meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
		_meters.Start();
	}

	/// <summary>Gets every activity that has ended.</summary>
	public ConcurrentQueue<Activity> Stopped { get; } = new();

	/// <summary>Gets the measurements, in the order they were made.</summary>
	public ConcurrentQueue<(string Instrument, double Value, string Tags)> Measurements { get; } = new();

	/// <summary>Gets everything that was reported, as text.</summary>
	public IEnumerable<string> Everything =>
		Stopped.Select(static span => $"{span.DisplayName} {span.StatusDescription} {Text(span.TagObjects)} {string.Join(' ', span.Events.Select(static raised => raised.Name))}")
			.Concat(Measurements.Select(static measured => $"{measured.Instrument} {measured.Tags}"));

	/// <summary>Gets the values of one instrument with their tags.</summary>
	public (double Value, string Tags)[] Of(string instrument) =>
		[.. Measurements.Where(measured => measured.Instrument == instrument).Select(static measured => (measured.Value, measured.Tags))];

	public void Dispose()
	{
		_meters.Dispose();
		_activities.Dispose();
		_root.Dispose();
	}

	private static string Text(IEnumerable<KeyValuePair<string, object?>> tags) =>
		string.Join(
			';',
			tags.OrderBy(static tag => tag.Key, StringComparer.Ordinal).Select(static tag => string.Create(CultureInfo.InvariantCulture, $"{tag.Key}={tag.Value}")));

	private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		if (Activity.Current?.RootId == _root.RootId)
		{
			Measurements.Enqueue((instrument.Name, value, Text(tags.ToArray())));
		}
	}
}
