// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Where the checks read the numbers they judge: a snapshot of the counters of the telemetry of this process, taken for a window.
/// </summary>
/// <remarks>
/// <para>
/// A check of this package is a function of one snapshot and its options, so no check reaches the counters of the engine, which belong to the core. The checks that <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/>
/// registers read the source that the container resolves, which is <see cref="TelemetryHealthSource"/> unless a registration of the host, or of a test, replaced it.
/// </para>
/// </remarks>
internal interface IHealthSource
{
	/// <summary>Takes a snapshot of the numbers the checks judge.</summary>
	/// <param name="window">How far back the members that count within a window look; the window of the options of the check.</param>
	/// <returns>The snapshot.</returns>
	NetTillerHealthSnapshot Read(TimeSpan window);
}
