// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// An <see cref="IMeterFactory"/> that hands out private meters, so telemetry tests never observe other tests' measurements.
/// </summary>
internal sealed class TestMeterFactory : IMeterFactory
{
	private readonly List<Meter> _meters = [];

	/// <summary>Gets the meters created by this factory.</summary>
	public IReadOnlyList<Meter> Meters => _meters;

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		Meter meter = new(options.Name, options.Version, options.Tags, this);
		_meters.Add(meter);
		return meter;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Meter meter in _meters)
		{
			meter.Dispose();
		}
	}
}
