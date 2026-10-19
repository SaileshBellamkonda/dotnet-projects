// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// An <see cref="IMeterFactory"/> that keeps every meter it creates, so a test can see how the activities asked for their meter.
/// </summary>
internal sealed class RecordingMeterFactory : IMeterFactory
{
	/// <summary>
	/// Gets the meters created through this factory, in creation order.
	/// </summary>
	/// <value>The created meters.</value>
	public List<Meter> Meters { get; } = [];

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		Meter meter = new(options);
		Meters.Add(meter);
		return meter;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Meter meter in Meters)
		{
			meter.Dispose();
		}
	}
}
