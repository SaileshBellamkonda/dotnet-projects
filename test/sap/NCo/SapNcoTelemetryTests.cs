// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

using GoldBull.Sap.NCo.Diagnostics;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the span and the measurement of an RFC call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapNcoTelemetryTests
{
	/// <summary>
	/// Verifies that a failed call has a span and a measurement with the exception type, and without its message.
	/// </summary>
	[Fact]
	public void Call_OnAFailure_ReportsTheTypeAndNotTheMessage()
	{
		// Arrange
		List<Activity> activities = [];
		using ActivityListener activityListener = new()
		{
			ShouldListenTo = static source => source.Name == SapNcoDiagnostics.ActivitySourceName,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
			ActivityStopped = activities.Add,
		};
		ActivitySource.AddActivityListener(activityListener);

		List<KeyValuePair<string, object?>[]> measurements = [];
		using MeterListener meterListener = new()
		{
			InstrumentPublished = static (instrument, listener) =>
			{
				if (instrument.Meter.Name == SapNcoDiagnostics.MeterName && instrument.Name == SapNcoTelemetry.DURATION_NAME)
				{
					listener.EnableMeasurementEvents(instrument);
				}
			},
		};
		meterListener.SetMeasurementEventCallback<double>((_, _, tags, _) => measurements.Add(tags.ToArray()));
		meterListener.Start();

		// Act
		Assert.Throws<InvalidOperationException>(
			() => SapNcoTelemetry.Call("Z_TELEMETRY", "ERP", static () => throw new InvalidOperationException("secret")));

		// Assert
		Activity activity = Assert.Single(activities, static activity => (string?)activity.GetTagItem(SapNcoTelemetry.FUNCTION_TAG) == "Z_TELEMETRY");
		Assert.Equal(ActivityStatusCode.Error, activity.Status);
		Assert.Equal(typeof(InvalidOperationException).FullName, activity.GetTagItem(SapNcoTelemetry.ERROR_TAG));
		Assert.DoesNotContain("secret", activity.StatusDescription, StringComparison.Ordinal);

		KeyValuePair<string, object?>[] tags = Assert.Single(measurements, static tags => tags.Any(static tag => (string?)tag.Value == "Z_TELEMETRY"));
		Assert.Contains(new KeyValuePair<string, object?>(SapNcoTelemetry.DESTINATION_TAG, "ERP"), tags);
		Assert.Contains(tags, static tag => tag.Key == SapNcoTelemetry.ERROR_TAG);
	}
}
