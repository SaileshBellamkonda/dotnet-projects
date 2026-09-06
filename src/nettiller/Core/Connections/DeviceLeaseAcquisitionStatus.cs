// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The answer of an <see cref="IDeviceLeaseStore"/> to a <see cref="DeviceLeaseClaim"/>.
/// </summary>
/// <remarks>
/// <para>
/// A store answers a claim at once; it never waits for room. An unreachable store is not an answer: it throws, and the coordinator applies the failure policy of the request.
/// </para>
/// </remarks>
public enum DeviceLeaseAcquisitionStatus
{
	/// <summary>The slots were granted. <see cref="DeviceLeaseAcquisition.Grant"/> describes the grant.</summary>
	Granted = 0,

	/// <summary>There is no room for the claim now. The store holds nothing for it, and <see cref="DeviceLeaseAcquisition.Grant"/> is <see langword="null"/>.</summary>
	Busy = 1,
}
