// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An <see cref="IDeviceLeaseCoordinator"/> over another one whose leases a test can lose, and whose store it can make fail: a request that fails open is then still granted, as a shared coordinator grants it.
/// </summary>
/// <param name="inner">The coordinator that counts.</param>
internal sealed class SwitchableLeaseCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
{
	private readonly Lock _gate = new();

	private readonly List<CancellationTokenSource> _sources = [];

	private readonly List<DeviceLeaseRequest> _requests = [];

	/// <summary>Gets or sets whether the store fails.</summary>
	public bool StoreFails { get; set; }

	/// <summary>Gets every claim that was asked for.</summary>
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

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_requests.Add(request);
		}

		if (StoreFails && request.FailurePolicy != DeviceLeaseFailurePolicy.FailOpen)
		{
			throw new DeviceLeaseStoreException("The lease store of the test fails.");
		}

		DeviceLease lease = await inner.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
		CancellationTokenSource source = new();
		lock (_gate)
		{
			_sources.Add(source);
		}

		return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, lease.DisposeAsync, source.Token);
	}

	/// <summary>Loses every lease that was granted: cancels its lost token.</summary>
	/// <returns>A task that ends when the callbacks of the tokens have run.</returns>
	public async ValueTask LoseAllAsync()
	{
		CancellationTokenSource[] sources;
		lock (_gate)
		{
			sources = [.. _sources];
		}

		foreach (CancellationTokenSource source in sources)
		{
			await source.CancelAsync().ConfigureAwait(false);
		}
	}
}
