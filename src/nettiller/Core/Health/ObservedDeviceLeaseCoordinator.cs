// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Wraps an <see cref="IDeviceLeaseCoordinator"/> and counts what passes through it, so that the health checks see the device slots of any coordinator, the default one or one an application registered.
/// </summary>
/// <remarks>
/// <para>
/// The wrapper changes nothing a caller can see: it forwards the request, returns a lease with the same key, slots, fencing token and lost token, and rethrows every failure unchanged. It counts the slots held (and
/// the capacity of the devices that hold them), the acquisitions that are waiting, the acquisitions that failed with a <see cref="DeviceBusyException"/>, the time of the last grant or release, and the leases whose
/// <see cref="DeviceLease.LostToken"/> fires while a caller still holds them. An acquisition counts as waiting when the coordinator has not completed it by the time it returns, which is what a caller that
/// waits for a slot, or for a store, experiences.
/// </para>
/// <para>
/// Counting is at this boundary because every lease of the client passes it, whichever operation takes it, and because the in-process coordinator cannot lose a lease while a shared one can: only a wrapper sees both.
/// The counters never receive an exception, a message or a host: the device key reaches the table of held slots of <see cref="NetTillerLeaseCounters"/> and stays there.
/// </para>
/// </remarks>
/// <param name="inner">The coordinator that grants the leases.</param>
/// <param name="counters">The counters the wrapper feeds.</param>
internal sealed class ObservedDeviceLeaseCoordinator(IDeviceLeaseCoordinator inner, NetTillerLeaseCounters counters) : IDeviceLeaseCoordinator
{
	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		request.ThrowIfInvalid();

		DeviceLease lease;
		bool waiting = false;
		try
		{
			ValueTask<DeviceLease> pending = inner.AcquireAsync(request, cancellationToken);
			if (!pending.IsCompleted)
			{
				waiting = true;
				counters.WaitStarted();
			}

			lease = await pending.ConfigureAwait(false);
		}
		catch (DeviceBusyException) when (!request.IsProbe)
		{
			counters.Busy();
			throw;
		}
		finally
		{
			if (waiting)
			{
				counters.WaitEnded();
			}
		}

		counters.Granted(lease.Key, request.Capacity, lease.Slots);
		CancellationTokenRegistration lostRegistration = lease.LostToken.CanBeCanceled ? lease.LostToken.Register(counters.Lost) : default;
		return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, () => ReleaseAsync(lease, lostRegistration), lease.LostToken);
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The registered callback only counts, so the synchronous Dispose waits for no work worth yielding for.")]
	[SuppressMessage("Usage", "VSTHRD103:Call async methods when in an async method", Justification = "The registered callback only counts, so the synchronous Dispose waits for no work worth yielding for.")]
	private async ValueTask ReleaseAsync(DeviceLease lease, CancellationTokenRegistration lostRegistration)
	{
		try
		{
			await lease.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			lostRegistration.Dispose();
			counters.Released(lease.Key, lease.Slots);
		}
	}
}
