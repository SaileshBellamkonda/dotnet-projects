// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The shared record of who holds the management sessions of which device: the place where a lease coordinator keeps its leases when several processes limit the sessions to the same devices.
/// </summary>
/// <remarks>
/// <para>
/// A store decides capacity where the shared state lives, so the decision is atomic: the first claim for a key that finds it free fixes the capacity while any grant of the key is held, the slots of one claim are granted
/// together or not at all, and a claim for more slots than the capacity gets the capacity. A store never waits for room: it answers at once with a <see cref="DeviceLeaseAcquisition"/> that is granted or busy, and the
/// coordinator waits and asks again. A grant lasts for its <see cref="DeviceLeaseGrant.Ttl"/> counted on the clock of the store, which is the only clock that decides expiry; the holder renews the grant before it lapses, and
/// a grant that lapsed frees its slots whether or not its holder is still alive. Every grant gets a fencing token of at least 1 that is greater than the token of every earlier grant of the same key, also after those
/// grants were released or lapsed, and that is different for every grant that is held at the same time (the token 0
/// marks a lease that no store gave, so a store never hands it out). A store is shared by every credential domain of
/// the service provider, is safe for concurrent calls, and must not use the key as a
/// metric tag.
/// </para>
/// <para>
/// <b>Calls that never return.</b> The coordinator bounds the claims and the releases it makes on the clock it was given (a claim by what is left of the wait limit of the request, at least five seconds; a release by five seconds
/// at most) and abandons a call that runs out of time, after it cancels the token of the call, so a store should look at its token. A store should still apply timeouts of its own to the connections it uses: the coordinator
/// does not bound a renewal, and a request that waits without limit does not bound its claims.
/// </para>
/// <para>
/// <b>Failures.</b> A store that cannot be reached throws; any exception other than an <see cref="OperationCanceledException"/> of the caller's token means the store is unavailable, and the coordinator then applies the
/// failure policy of the request (<see cref="DeviceLeaseFailurePolicy"/>). A call with a token that is already cancelled ends with an <see cref="OperationCanceledException"/> before it changes anything. A claim or a grant
/// that is <see langword="null"/> is a programming error (<see cref="ArgumentNullException"/>), and a claim that <see cref="DeviceLeaseClaim.Validate"/> reports as not valid is refused with an
/// <see cref="ArgumentException"/> before anything is taken. Release is idempotent and never frees the slots of a later holder.
/// </para>
/// <para>
/// <b>Registering a store.</b> A plugin, or the host, registers its store with <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}"/> (or the overload that takes an instance) on the builder that <c>AddNetTiller</c>
/// returned; a package that supplies a store has a verb of its own, written on the public feature operations with <see cref="LeaseStoreBuilderExtensions.AddStoreBackedCoordinator"/>. The call replaces the lease coordinator
/// of the container by one that keeps its leases in the store, and a later <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> replaces the store in turn. The store and the coordinator are one choice of the container, made once: the same selection from two builders is reported
/// as a problem when the options of NetTiller are validated.
/// </para>
/// <para>
/// <b>Checking a store.</b> The lease store scenarios of <c>NetTiller.Testing</c> (<c>LeaseStoreContractScenarios</c>, run through a test adapter such as the <c>LeaseStoreContractTests</c> of the repository test kit) check the contract above for any implementation, with a harness
/// that supplies the store, its clock, and what it says about itself.
/// </para>
/// </remarks>
public interface IDeviceLeaseStore
{
	/// <summary>Asks for the slots of a device without waiting for them.</summary>
	/// <param name="claim">What to take.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the answer: a grant, or busy when the claim does not fit now (the store holds nothing for it then).</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default);

	/// <summary>Extends a grant by its time-to-live, counted from now on the clock of the store.</summary>
	/// <param name="grant">The grant to renew.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the grant was extended; <see langword="false"/> when it lapsed, was released, or its slots went to another holder.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default);

	/// <summary>Gives the slots of a grant back.</summary>
	/// <param name="grant">The grant to release.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the slots are free. Releasing a grant that was released or lapsed changes nothing.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default);
}
