// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.DTFx.Testing;

/// <summary>
/// An <see cref="IMeterFactory"/> that scopes every meter it creates to itself, so a <see cref="MeasurementCollector"/> hears only the activities built over this factory and never the process-wide shared meter other tests may touch at the same time.
/// </summary>
/// <remarks>
/// Like the factory of the host, it hands out one meter per name: asking again for a name returns the meter created for it. This type is safe for concurrent use.
/// </remarks>
public sealed class TestMeterFactory : IMeterFactory
{
	private readonly Lock _gate = new();

	private readonly Dictionary<string, Meter> _meters = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the meters created so far.
	/// </summary>
	/// <value>A snapshot of the meters, one per name.</value>
	public IReadOnlyList<Meter> Meters
	{
		get
		{
			lock (_gate)
			{
				return [.. _meters.Values];
			}
		}
	}

	/// <inheritdoc/>
	public Meter Create(MeterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		lock (_gate)
		{
			if (!_meters.TryGetValue(options.Name, out Meter? meter))
			{
				meter = new Meter(options.Name, options.Version, options.Tags, scope: this);
				_meters.Add(options.Name, meter);
			}

			return meter;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			foreach (Meter meter in _meters.Values)
			{
				meter.Dispose();
			}

			_meters.Clear();
		}
	}
}
