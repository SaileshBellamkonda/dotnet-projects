// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Collects every measurement that the instruments of one meter name record, for the meters one <see cref="IMeterFactory"/> created.
/// </summary>
/// <remarks>
/// The meters of a factory carry that factory as their scope, so a collector sees only the activities that ran against its own host, even though test classes run in parallel and
/// the meters of all of them share the same names.
/// </remarks>
internal sealed class MeasurementCollector : IDisposable
{
	private readonly MeterListener _listener = new();

	private readonly ConcurrentQueue<Recorded> _measurements = new();

	/// <summary>Initializes a new instance of the <see cref="MeasurementCollector"/> class and starts listening.</summary>
	/// <param name="scope">The meter factory whose meters are listened to.</param>
	/// <param name="meterName">The name of the meters to listen to.</param>
	public MeasurementCollector(IMeterFactory scope, string meterName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(meterName);

		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, scope) && instrument.Meter.Name == meterName)
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => _measurements.Enqueue(new Recorded(instrument.Meter.Version, instrument.Name, value)));
		_listener.Start();
	}

	/// <summary>Gets every measurement recorded so far, in arrival order.</summary>
	public IReadOnlyList<Recorded> Measurements => [.. _measurements];

	/// <summary>Counts the measurements recorded by the meters of one version.</summary>
	/// <param name="meterVersion">The meter version.</param>
	/// <returns>The number of measurements.</returns>
	public int CountOfVersion(string meterVersion) => _measurements.Count(measurement => measurement.MeterVersion == meterVersion);

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();

	/// <summary>One recorded measurement.</summary>
	/// <param name="MeterVersion">The version of the meter that recorded it.</param>
	/// <param name="Instrument">The name of the instrument that recorded it.</param>
	/// <param name="Value">The recorded value.</param>
	internal sealed record Recorded(string? MeterVersion, string Instrument, long Value);
}
