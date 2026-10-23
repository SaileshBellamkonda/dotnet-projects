// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IDeviceLeaseCoordinator"/> that delegates to another one and reports the requests it served and the moment each lease is released.
/// </summary>
/// <param name="inner">The coordinator that decides.</param>
/// <param name="events">The log that receives <c>lease:acquire</c> and <c>lease:release</c>, or <see langword="null"/>.</param>
internal sealed class RecordingLeaseCoordinator(IDeviceLeaseCoordinator inner, EventLog? events = null) : IDeviceLeaseCoordinator
{
	private readonly Lock _gate = new();

	private readonly List<DeviceLeaseRequest> _requests = [];

	private int _releases;

	/// <summary>Gets a snapshot of the requests, in order.</summary>
	public IReadOnlyList<DeviceLeaseRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Gets how many leases were released.</summary>
	public int Releases => Volatile.Read(ref _releases);

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_gate)
		{
			_requests.Add(request);
		}

		DeviceLease lease = await inner.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
		events?.Add("lease:acquire");
		return new DeviceLease(
			lease.Key,
			lease.Slots,
			lease.FenceToken,
			async () =>
			{
				events?.Add("lease:release");
				_ = Interlocked.Increment(ref _releases);
				await lease.DisposeAsync().ConfigureAwait(false);
			},
			lease.LostToken);
	}
}
