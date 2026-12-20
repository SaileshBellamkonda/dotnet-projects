// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Sap.NCo.Diagnostics;

/// <summary>
/// The spans and metrics of the RFC calls that this library makes.
/// </summary>
/// <remarks>
/// <para>Only function and destination names and exception types are reported: messages and parameters can hold data.</para>
/// </remarks>
internal static class SapNcoTelemetry
{
	internal const string ACTIVITY_NAME = "sap.rfc.call";
	internal const string DURATION_NAME = "sap.rfc.client.duration";
	internal const string CONNECTIONS_NAME = "sap.rfc.client.connections";
	internal const string FUNCTION_TAG = "sap.rfc.function";
	internal const string DESTINATION_TAG = "sap.rfc.destination";
	internal const string STATE_TAG = "sap.rfc.connection.state";
	internal const string ERROR_TAG = "error.type";

	private static readonly ActivitySource _source = new(SapNcoDiagnostics.ActivitySourceName);
	private static readonly Meter _meter = new(SapNcoDiagnostics.MeterName);
	private static readonly Histogram<double> _duration = _meter.CreateHistogram<double>(DURATION_NAME, unit: "s", description: "The duration of RFC calls.");

	// The destinations whose pools are reported.
	private static readonly ConcurrentDictionary<string, bool> _destinations = new(StringComparer.Ordinal);

	static SapNcoTelemetry() =>
		_meter.CreateObservableUpDownCounter(CONNECTIONS_NAME, ObserveConnections, unit: "{connection}", description: "The connections of each destination, used and idle.");

	/// <summary>Reports the connection pool of a destination from now on.</summary>
	/// <param name="destinationName">The destination name.</param>
	internal static void Watch(string destinationName) => _destinations[destinationName] = true;

	/// <summary>Invokes a function with a span and a duration measurement.</summary>
	/// <param name="function">The function.</param>
	/// <param name="destination">The destination.</param>
	internal static void Invoke(IRfcFunction function, RfcDestination destination) =>
		Call(function.Metadata.Name, destination.Name, () => function.Invoke(destination));

	/// <summary>Runs one RFC call with a span and a duration measurement.</summary>
	/// <param name="functionName">The function module.</param>
	/// <param name="destinationName">The destination.</param>
	/// <param name="call">The call.</param>
	internal static void Call(string functionName, string destinationName, Action call)
	{
		using Activity? activity = _source.StartActivity(ACTIVITY_NAME, ActivityKind.Client);
		activity?.SetTag(FUNCTION_TAG, functionName);
		activity?.SetTag(DESTINATION_TAG, destinationName);

		TagList tags = new() { { FUNCTION_TAG, functionName }, { DESTINATION_TAG, destinationName } };
		long started = Stopwatch.GetTimestamp();
		try
		{
			call();
		}
		catch (Exception exception)
		{
			activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
			activity?.SetTag(ERROR_TAG, exception.GetType().FullName);
			tags.Add(ERROR_TAG, exception.GetType().FullName);
			throw;
		}
		finally
		{
			_duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
		}
	}

	private static List<Measurement<int>> ObserveConnections()
	{
		List<Measurement<int>> measurements = [];
		foreach (string name in _destinations.Keys)
		{
			try
			{
				RfcDestinationMonitor monitor = RfcDestinationManager.GetDestination(name).Monitor;
				measurements.Add(Measure(monitor.UsedConnectionCount, name, "used"));
				measurements.Add(Measure(monitor.PooledConnectionCount, name, "idle"));
			}
			catch (RfcBaseException)
			{
				// A destination that NCo cannot describe now has nothing to report; the others still do.
			}
		}

		return measurements;
	}

	private static Measurement<int> Measure(int count, string destinationName, string state) =>
		new(count, new KeyValuePair<string, object?>(DESTINATION_TAG, destinationName), new KeyValuePair<string, object?>(STATE_TAG, state));
}
