// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// An <see cref="IMeterFactory"/> that scopes every meter it creates to itself, so a <see cref="MeasurementCollector"/> hears only the orchestration built over this factory and never the process-wide shared meter other tests may touch at the same time.
/// </summary>
internal sealed class TestMeterFactory : IMeterFactory
{
	private readonly List<Meter> _meters = [];

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		Meter meter = new(options.Name, options.Version, options.Tags, scope: this);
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

		_meters.Clear();
	}
}
