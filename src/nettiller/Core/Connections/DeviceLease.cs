// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The right to hold a number of management sessions of one device, until it is disposed.
/// </summary>
/// <remarks>
/// <para>
/// A lease is granted by an <see cref="IDeviceLeaseCoordinator"/>. <see cref="FenceToken"/> increases with every grant for a key, so a store that sees the tokens of two writers can reject the older
/// one. <see cref="LostToken"/> is cancelled when the coordinator learns that the lease is no longer valid (a shared lease that could not be renewed, that the store lapsed because a renewal came too late, or that is still held when its coordinator is disposed); the lease of the in-process coordinator
/// cannot be lost, so its token never fires.
/// </para>
/// <para>
/// <see cref="DisposeAsync"/> releases the slots, once: later calls, from any thread, do nothing. The lease is the unit of release, so the owner disposes it on every path, including a cancelled
/// operation and a failed connection.
/// </para>
/// </remarks>
public sealed class DeviceLease : IAsyncDisposable
{
	private Func<ValueTask>? _release;

	/// <summary>Initializes a new instance of the <see cref="DeviceLease"/> class.</summary>
	/// <param name="key">The identity of the device.</param>
	/// <param name="slots">How many slots the lease holds.</param>
	/// <param name="fenceToken">The fencing token of the grant.</param>
	/// <param name="release">What to do when the lease is disposed; it runs at most once.</param>
	/// <param name="lostToken">A token that is cancelled when the lease is lost; the default token for a lease that cannot be lost.</param>
	/// <exception cref="ArgumentException"><paramref name="key"/> is <see langword="null"/>, empty or whitespace.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="release"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="slots"/> is less than 1.</exception>
	public DeviceLease(string key, int slots, long fenceToken, Func<ValueTask> release, CancellationToken lostToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentOutOfRangeException.ThrowIfLessThan(slots, 1);
		ArgumentNullException.ThrowIfNull(release);

		Key = key;
		Slots = slots;
		FenceToken = fenceToken;
		LostToken = lostToken;
		_release = release;
	}

	/// <summary>Gets the identity of the device.</summary>
	/// <value>The key of the request that was granted.</value>
	public string Key { get; }

	/// <summary>Gets how many slots the lease holds.</summary>
	/// <value>At least 1; less than the requested number when the device allows fewer sessions in all.</value>
	public int Slots { get; }

	/// <summary>Gets the fencing token of the grant.</summary>
	/// <value>A number that is greater than the token of every earlier grant for the same key. It is 0 for a lease that a
	/// coordinator granted under the limit of the local process because its store could not be reached
	/// (<see cref="DeviceLeaseFailurePolicy.FailOpen"/>): no store gave it, and it is older than any real grant, so a
	/// downstream that fences rejects it.</value>
	public long FenceToken { get; }

	/// <summary>Gets a token that is cancelled when the lease is lost.</summary>
	/// <value>A token that never fires for a lease that cannot be lost.</value>
	public CancellationToken LostToken { get; }

	/// <summary>Releases the slots of the lease.</summary>
	/// <returns>A task that completes when the slots are released. A second call returns at once.</returns>
	public ValueTask DisposeAsync()
	{
		Func<ValueTask>? release = Interlocked.Exchange(ref _release, null);
		return release is null ? ValueTask.CompletedTask : release();
	}
}
