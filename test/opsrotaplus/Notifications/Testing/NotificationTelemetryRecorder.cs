// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Records the measurements and spans of the OpsRotaPlus telemetry that the current test makes, and no others: tests of
/// one assembly run in parallel and share the meter. The names are written out, so that a renamed one fails here.
/// </summary>
public sealed class NotificationTelemetryRecorder : IDisposable
{
	private const string NAME = "GoldBull.OpsRotaPlus";

	// Follows the asynchronous flow of the test, which is the flow that records.
	private static readonly AsyncLocal<NotificationTelemetryRecorder?> _current = new();

	private readonly MeterListener _meters = new();
	private readonly ActivityListener _activities;
	private readonly List<(string Instrument, double Value, Dictionary<string, object?> Tags)> _measurements = [];
	private readonly List<Activity> _spans = [];

	/// <summary>Starts recording what the flow of the caller publishes.</summary>
	public NotificationTelemetryRecorder()
	{
		_current.Value = this;
		_meters.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name == NAME)
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
		_meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
		_meters.Start();

		_activities = new ActivityListener
		{
			ShouldListenTo = static source => source.Name == NAME,
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity =>
			{
				if (_current.Value == this)
				{
					_spans.Add(activity);
				}
			},
		};
		ActivitySource.AddActivityListener(_activities);
	}

	/// <summary>Asserts that exactly one send was recorded, as accepted.</summary>
	public void AssertSent(string channel, string provider)
	{
		Dictionary<string, object?> tags = Tags(channel, provider);

		Assert.Equal(["opsrotaplus.notification.duration", "opsrotaplus.notification.sent"], _measurements.Select(static m => m.Instrument).Order(StringComparer.Ordinal));
		Assert.All(_measurements, m => Assert.Equal(tags, m.Tags));
		Activity span = AssertSpan(tags);
		Assert.NotEqual(ActivityStatusCode.Error, span.Status);
	}

	/// <summary>Asserts that exactly one send was recorded, as failed with the given error type.</summary>
	public void AssertFailed(string channel, string provider, string errorType)
	{
		Dictionary<string, object?> tags = Tags(channel, provider);
		Dictionary<string, object?> failureTags = new(tags) { ["error.type"] = errorType };

		Assert.Equal(["opsrotaplus.notification.duration", "opsrotaplus.notification.failures"], _measurements.Select(static m => m.Instrument).Order(StringComparer.Ordinal));
		Assert.Equal(failureTags, _measurements.Single(static m => m.Instrument == "opsrotaplus.notification.failures").Tags);
		Assert.Equal(tags, _measurements.Single(static m => m.Instrument == "opsrotaplus.notification.duration").Tags);
		Activity span = AssertSpan(failureTags);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
	}

	/// <summary>Asserts that no tag of a measurement or a span, and no status text, holds any of the secrets.</summary>
	public void AssertNoSecret(params string[] secrets)
	{
		string[] values =
		[
			.. _measurements.SelectMany(static m => m.Tags.Values).Select(static value => value?.ToString() ?? string.Empty),
			.. _spans.SelectMany(static span => span.TagObjects).Select(static tag => tag.Value?.ToString() ?? string.Empty),
			.. _spans.Select(static span => span.StatusDescription ?? string.Empty),
			.. _spans.SelectMany(static span => span.Events).Select(static e => e.Name),
		];

		Assert.All(secrets, secret => Assert.DoesNotContain(values, value => value.Contains(secret, StringComparison.Ordinal)));
	}

	/// <summary>Stops recording.</summary>
	public void Dispose()
	{
		_meters.Dispose();
		_activities.Dispose();
	}

	private static Dictionary<string, object?> Tags(string channel, string provider)
		=> new(StringComparer.Ordinal) { ["opsrotaplus.channel"] = channel, ["opsrotaplus.provider"] = provider };

	private Activity AssertSpan(Dictionary<string, object?> tags)
	{
		Activity span = Assert.Single(_spans);
		Assert.Equal("opsrotaplus.notification.send", span.OperationName);
		Assert.Equal(ActivityKind.Client, span.Kind);
		Assert.Equal(tags, span.TagObjects.ToDictionary(static tag => tag.Key, static tag => tag.Value, StringComparer.Ordinal));

		return span;
	}

	private void Record(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		if (_current.Value == this)
		{
			_measurements.Add((instrument, value, new Dictionary<string, object?>(tags.ToArray(), StringComparer.Ordinal)));
		}
	}
}
