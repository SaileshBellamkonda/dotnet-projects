// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// One of the dates of a <see cref="DeviceLifecycleRecord"/>.
/// </summary>
public enum LifecycleDateKind
{
	/// <summary><see cref="DeviceLifecycleRecord.EndOfSale"/>.</summary>
	EndOfSale = 0,

	/// <summary><see cref="DeviceLifecycleRecord.EndOfSoftwareMaintenance"/>.</summary>
	EndOfSoftwareMaintenance = 1,

	/// <summary><see cref="DeviceLifecycleRecord.EndOfSecurityUpdates"/>.</summary>
	EndOfSecurityUpdates = 2,

	/// <summary><see cref="DeviceLifecycleRecord.EndOfSupport"/>.</summary>
	EndOfSupport = 3,
}
