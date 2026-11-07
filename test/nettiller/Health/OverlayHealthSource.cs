// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The source of the checks in an end-to-end test: the real snapshot of the telemetry of the container, changed by a test for the numbers that no scripted device produces.
/// </summary>
/// <param name="health">The health service of the container.</param>
/// <param name="adjust">What a test changes in the real snapshot.</param>
internal sealed class OverlayHealthSource(NetTillerHealth health, Func<NetTillerHealthSnapshot, NetTillerHealthSnapshot> adjust) : IHealthSource
{
	/// <inheritdoc/>
	public NetTillerHealthSnapshot Read(TimeSpan window) => adjust(health.GetSnapshot(window));
}
