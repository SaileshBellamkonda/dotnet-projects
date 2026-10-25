// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// An <see cref="IMeterFactory"/> that hands out private meters, so telemetry tests never observe other tests' measurements. As the factory of a host does, it returns the meter it already has for a name, and it can be
/// called from several threads.
/// </summary>
internal sealed class TestMeterFactory : IMeterFactory
{
	private readonly Lock _sync = new();

	private readonly List<Meter> _meters = [];

	/// <summary>Gets the meters created by this factory, as they are now.</summary>
	public IReadOnlyList<Meter> Meters
	{
		get
		{
			lock (_sync)
			{
				return [.. _meters];
			}
		}
	}

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		lock (_sync)
		{
			Meter? meter = _meters.Find(existing => string.Equals(existing.Name, options.Name, StringComparison.Ordinal));
			if (meter is null)
			{
				meter = new Meter(options.Name, options.Version, options.Tags, this);
				_meters.Add(meter);
			}

			return meter;
		}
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
