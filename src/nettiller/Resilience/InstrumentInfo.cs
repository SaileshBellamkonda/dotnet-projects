// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// One counter that this package puts on the meter of NetTiller: the name, the unit, the tag keys of every measurement and the description it is created with.
/// </summary>
/// <remarks>
/// <para>
/// The declaration is data, and this record is the only place in the package that creates a counter from it (<see cref="CreateCounter"/>), so a name, a unit and a description cannot differ between the place that declares them and the place that creates the instrument.
/// The tag keys are a subset of the keys that NetTiller allows a metric to carry (the outcome); a device, a host and the state of a device are never among them.
/// </para>
/// </remarks>
/// <param name="Name">The instrument name, <c>nettiller.&lt;area&gt;.&lt;noun&gt;</c>.</param>
/// <param name="Unit">The unit, a UCUM annotation in braces for a count of things.</param>
/// <param name="TagKeys">The tag keys of every measurement; empty for an instrument with no tag.</param>
/// <param name="Description">The description the instrument is created with.</param>
internal sealed record InstrumentInfo(string Name, string Unit, IReadOnlyList<string> TagKeys, string Description)
{
	/// <summary>Creates the counter on a meter, with the name, the unit and the description of this declaration.</summary>
	/// <param name="meter">The meter; in production the meter of <see cref="NetTillerTelemetry"/>, so that the counter lands next to the instruments of the engine.</param>
	/// <returns>The new counter. Every call creates another instrument, so a guard calls this once.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="meter"/> is <see langword="null"/>.</exception>
	internal Counter<long> CreateCounter(Meter meter)
	{
		ArgumentNullException.ThrowIfNull(meter);

		return meter.CreateCounter<long>(Name, Unit, Description);
	}
}
