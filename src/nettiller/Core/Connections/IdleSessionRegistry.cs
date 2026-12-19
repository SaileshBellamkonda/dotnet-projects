// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The pools of one container that keep idle connections, and the claims of device slots that are under way, so that an idle connection of any pool gives up its slot to a caller of any other.
/// </summary>
/// <remarks>
/// <para>
/// A container has one, beside its one lease coordinator: the session pool of every client and the endpoint pool of every credential domain register with it. The cap of a device is one for all of them, so a claim closes idle
/// connections of any pool and any domain that hold slots of its key. Connections of other processes that share a lease store are out of reach. They give up their slots when their idle time passes.
/// </para>
/// <para>
/// <b>Locking.</b> A pool asks <see cref="IsClaimed"/> inside its own gate. The registry therefore never calls a pool while it holds its own lock, and no lock is held while a close or a claim is awaited, so the two cannot wait
/// for each other.
/// </para>
/// </remarks>
internal sealed class IdleSessionRegistry
{
	private readonly Lock _gate = new();

	private readonly List<IIdleSessionHolder> _holders = [];

	// The claims that are under way, by the key of the lease: a connection that comes back for that key is closed and not pooled, so the claim gets the slot.
	private readonly Dictionary<string, int> _claims = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Adds a pool.</summary>
	/// <param name="holder">The pool.</param>
	internal void Add(IIdleSessionHolder holder)
	{
		lock (_gate)
		{
			_holders.Add(holder);
		}
	}

	/// <summary>Removes a pool that is disposed.</summary>
	/// <param name="holder">The pool.</param>
	internal void Remove(IIdleSessionHolder holder)
	{
		lock (_gate)
		{
			_ = _holders.Remove(holder);
		}
	}

	/// <summary>Gets whether a claim of a slot of a key is under way.</summary>
	/// <param name="leaseKey">The key of the lease, in any case.</param>
	/// <returns><see langword="true"/> when a caller is asking for a slot of the key now.</returns>
	internal bool IsClaimed(string leaseKey)
	{
		lock (_gate)
		{
			return _claims.ContainsKey(leaseKey);
		}
	}

	/// <summary>Claims the slots of a request, closing the idle connections that hold slots of its key when the slots are not free.</summary>
	/// <param name="leases">The coordinator that decides.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the slots and for the closes. Cancelling it ends the wait at once and leaves the closes to finish on their own.</param>
	/// <returns>A task that returns the lease.</returns>
	/// <exception cref="DeviceBusyException">No slot became free within the wait limit of the request.</exception>
	/// <remarks>
	/// <para>
	/// When no pool keeps a connection that holds a slot of the key, the request is made as it is. Otherwise the coordinator is asked without waiting first, so that a free slot closes nothing and the refusal of a full device is not a wait for a slot that
	/// an idle connection never gives up. That question is marked as a probe (<see cref="DeviceLeaseRequest.IsProbe"/>), which the health counters do not count. Only when it is refused are the idle connections closed.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async ValueTask<DeviceLease> ClaimAsync(IDeviceLeaseCoordinator leases, DeviceLeaseRequest request, CancellationToken cancellationToken)
	{
		string key = request.Key.Trim();

		// Registered before the pools are asked: a connection that comes back afterwards sees the claim and is closed, and one that came back before is found idle.
		BeginClaim(key);
		try
		{
			if (Array.Exists(Holders(), holder => holder.HasIdleOf(key)))
			{
				try
				{
					return await leases.AcquireAsync(request with { WaitTimeout = TimeSpan.Zero, IsProbe = true }, cancellationToken).ConfigureAwait(false);
				}
				catch (DeviceBusyException)
				{
					await Task.WhenAll(Holders().Select(holder => holder.CloseIdleOfAsync(key).AsTask())).WaitAsync(cancellationToken).ConfigureAwait(false);
				}
			}

			return await leases.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			EndClaim(key);
		}
	}

	private IIdleSessionHolder[] Holders()
	{
		lock (_gate)
		{
			return [.. _holders];
		}
	}

	private void BeginClaim(string leaseKey)
	{
		lock (_gate)
		{
			_claims[leaseKey] = _claims.GetValueOrDefault(leaseKey) + 1;
		}
	}

	private void EndClaim(string leaseKey)
	{
		lock (_gate)
		{
			if (_claims.TryGetValue(leaseKey, out int count) && count > 1)
			{
				_claims[leaseKey] = count - 1;
			}
			else
			{
				_ = _claims.Remove(leaseKey);
			}
		}
	}
}
