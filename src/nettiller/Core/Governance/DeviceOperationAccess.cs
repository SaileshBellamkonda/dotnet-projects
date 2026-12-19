// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The kind of access that a typed operation needs on a device.
/// </summary>
/// <remarks>
/// <para>
/// The values are numbered and append-only: a value is never renumbered or reused, and a consumer treats a value it does not know like <see cref="Unspecified"/>.
/// </para>
/// <para>
/// <see cref="Unspecified"/> must be treated as a write by anything that decides on access: an operation that does not say what it needs is judged by what it could do, never by what it did not claim.
/// </para>
/// </remarks>
public enum DeviceOperationAccess
{
	/// <summary>The operation does not say what access it needs. Treat it as <see cref="Write"/>.</summary>
	Unspecified = 0,

	/// <summary>The operation only reads the state of the device.</summary>
	Read = 1,

	/// <summary>The operation changes the configuration or the state of the device.</summary>
	Write = 2,

	/// <summary>The operation controls the device itself: a reboot, a factory reset, the activation of an image.</summary>
	Control = 3,

	/// <summary>The operation opens a subscription to updates from the device.</summary>
	Subscribe = 4,
}
