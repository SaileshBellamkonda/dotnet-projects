// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Describes one batch of devices that a fleet orchestration processes together.
/// </summary>
/// <param name="Start">The index of the wave's first device in the input target list.</param>
/// <param name="Count">The number of devices in the wave.</param>
/// <param name="IsCanary">Whether the wave is a canary wave (a single device processed on its own).</param>
internal readonly record struct FleetWave(int Start, int Count, bool IsCanary)
{
	/// <summary>
	/// Gets the index one past the wave's last device.
	/// </summary>
	/// <value>The exclusive end index.</value>
	public int End => Start + Count;
}
