// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What a lease coordinator does when the system behind it cannot be reached.
/// </summary>
/// <remarks>
/// <para>
/// The in-process coordinator has nothing to be unreachable and ignores the policy. A coordinator that shares leases between processes through a store (<see cref="IDeviceLeaseStore"/>) applies it per request: an operation that
/// changes a device chooses <see cref="FailClosed"/> (no lease means no operation: the request fails with a <see cref="DeviceLeaseStoreException"/>, and a held lease is lost once its renewals have failed for its whole time-to-live), a
/// read may choose <see cref="FailOpen"/> and fall back to the limit of the local process (the lease has the fencing token 0, and failing renewals never lose it). The client of NetTiller chooses it for the calls that only read (a
/// configuration read, a probe, a detection of the device type) and <see cref="FailClosed"/> for every other call.
/// </para>
/// </remarks>
public enum DeviceLeaseFailurePolicy
{
	/// <summary>Refuse the operation when the lease cannot be granted because the shared system is unavailable.</summary>
	FailClosed = 0,

	/// <summary>Continue under the limit of the local process when the shared system is unavailable.</summary>
	FailOpen = 1,
}
