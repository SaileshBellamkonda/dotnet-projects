// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The lease coordinator of the client that the connection guard scenarios build: it grants every request at once and counts the leases it granted and the leases that were released, so that a scenario can tell that a
/// refused or cancelled attempt gave its lease back.
/// </summary>
/// <remarks>
/// The scenarios make one call at a time to a device, or calls to different devices, so the limit of sessions of a device is never what ends a call: the coordinator does not count slots, only leases.
/// </remarks>
internal sealed class ConnectionGuardContractLeaseCoordinator : IDeviceLeaseCoordinator
{
	private int _acquired;

	private int _released;

	private long _fence;

	/// <summary>Gets how many leases were granted.</summary>
	/// <value>The number of leases granted so far.</value>
	internal int Acquired => Volatile.Read(ref _acquired);

	/// <summary>Gets how many leases were released.</summary>
	/// <value>The number of leases released so far, each counted once.</value>
	internal int Released => Volatile.Read(ref _released);

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller of AcquireAsync owns the lease and disposes it.")]
	public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		_ = Interlocked.Increment(ref _acquired);
		return ValueTask.FromResult(new DeviceLease(
			request.Key,
			request.Slots,
			Interlocked.Increment(ref _fence),
			() =>
			{
				_ = Interlocked.Increment(ref _released);
				return ValueTask.CompletedTask;
			}));
	}
}
