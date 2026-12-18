// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Limits how many management sessions are open to one device, and hands out the leases that prove a caller holds a share of that limit.
/// </summary>
/// <remarks>
/// <para>
/// A device has few management sessions (VTY lines), so every connection the client opens first asks the coordinator for a lease. The default coordinator counts the sessions of its service provider; a
/// coordinator that shares the count between processes replaces it. The contract does not change: the first request for a key fixes the
/// capacity, the slots of one request are granted together or not at all, a wait is bounded by <see cref="DeviceLeaseRequest.WaitTimeout"/> and ends with a
/// <see cref="DeviceBusyException"/>, and a cancelled wait holds nothing. A coordinator that shares the count between processes usually keeps it in an <see cref="IDeviceLeaseStore"/>: it renews each lease while it is held,
/// cancels <see cref="DeviceLease.LostToken"/> when a lease is lost, and, when the store cannot be reached, either refuses the request with a <see cref="DeviceLeaseStoreException"/> or continues under the limit of the process,
/// as <see cref="DeviceLeaseRequest.FailurePolicy"/> says; the store is chosen with <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/>.
/// </para>
/// <para>
/// An implementation is shared by every credential domain of the service provider, is safe for concurrent calls, and must not use the key as a metric tag.
/// </para>
/// <para>
/// <b>Registering a coordinator.</b> A plugin, or the host, registers its coordinator with <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> (or the overload that takes an instance) on the builder that
/// <c>AddNetTiller</c> returned. The call replaces the default and any earlier registration, and the client still takes its leases through the wrapper that counts the slots for the health checks. Two different plugins
/// that register different coordinators are reported as a problem when the options of NetTiller are validated. Registering an <see cref="IDeviceLeaseCoordinator"/> in the service collection before <c>AddNetTiller</c> is
/// still possible and is kept, as it always was; it is replaced only by a later <c>UseLeaseCoordinator</c>.
/// </para>
/// <para>
/// <b>Checking a coordinator.</b> The lease coordinator scenarios of <c>NetTiller.Testing</c> (<c>LeaseCoordinatorContractScenarios</c>, run through a test adapter such as the <c>LeaseCoordinatorContractTests</c> of the repository test kit) check the contract above for any
/// implementation, with a harness that supplies the coordinator, the clock its waits run on, and what it says about itself (whether it honours the time-to-live and the failure policy, can lose a lease, is shared
/// between processes, and waits in real time).
/// </para>
/// </remarks>
public interface IDeviceLeaseCoordinator
{
	/// <summary>Waits for the slots of a device and takes them together.</summary>
	/// <param name="request">What to acquire and how long to wait.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the lease. The caller disposes it to release the slots.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="request"/> is not valid; see <see cref="DeviceLeaseRequest.Validate"/>.</exception>
	/// <exception cref="DeviceBusyException">The slots did not become free within <see cref="DeviceLeaseRequest.WaitTimeout"/>; none is held then.</exception>
	/// <exception cref="DeviceLeaseStoreException">The coordinator keeps its leases in a store that could not be reached, and the request has the failure policy <see cref="DeviceLeaseFailurePolicy.FailClosed"/>; none is held then.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled; none is held then.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default);
}
