// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The members of an inventory file entry, which are the fields of a <see cref="DeviceInventoryEntry"/>.
/// </summary>
internal enum InventoryField
{
	/// <summary><see cref="DeviceInventoryEntry.Name"/>.</summary>
	Name,

	/// <summary><see cref="DeviceInventoryEntry.Host"/>.</summary>
	Host,

	/// <summary><see cref="DeviceInventoryEntry.Port"/>.</summary>
	Port,

	/// <summary><see cref="DeviceInventoryEntry.DeviceType"/>.</summary>
	DeviceType,

	/// <summary><see cref="DeviceInventoryEntry.CredentialDomain"/>.</summary>
	CredentialDomain,

	/// <summary><see cref="DeviceInventoryEntry.DeviceKey"/>.</summary>
	DeviceKey,

	/// <summary><see cref="DeviceInventoryEntry.EnterSequence"/>.</summary>
	EnterSequence,

	/// <summary><see cref="DeviceInventoryEntry.Attributes"/>.</summary>
	Attributes,
}
