// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The source of the checks in a container: the snapshot of the health service of the telemetry of this process.
/// </summary>
/// <param name="health">The health service of the telemetry of this process.</param>
internal sealed class TelemetryHealthSource(NetTillerHealth health) : IHealthSource
{
	/// <inheritdoc/>
	public NetTillerHealthSnapshot Read(TimeSpan window) => health.GetSnapshot(window);
}
