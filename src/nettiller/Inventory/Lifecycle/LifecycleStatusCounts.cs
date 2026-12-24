// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The number of devices of each status, skipped devices included.
/// </summary>
public sealed record LifecycleStatusCounts
{
	/// <summary>Gets the number of devices with <see cref="LifecycleStatus.Expired"/>.</summary>
	/// <value>Zero by default.</value>
	public int Expired { get; init; }

	/// <summary>Gets the number of devices with <see cref="LifecycleStatus.ExpiringSoon"/>.</summary>
	/// <value>Zero by default.</value>
	public int ExpiringSoon { get; init; }

	/// <summary>Gets the number of devices with <see cref="LifecycleStatus.Supported"/>.</summary>
	/// <value>Zero by default.</value>
	public int Supported { get; init; }

	/// <summary>Gets the number of devices with <see cref="LifecycleStatus.Unknown"/>.</summary>
	/// <value>Zero by default.</value>
	public int Unknown { get; init; }

	/// <summary>Gets the number of devices.</summary>
	/// <value>The sum of the four counts.</value>
	public int Total => Expired + ExpiringSoon + Supported + Unknown;
}
