// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What the client asks of the pool that keeps the sessions of its commands and configuration sends between calls.
/// </summary>
/// <remarks>
/// <para>
/// The interface is internal on purpose. The pool is not a seam: it holds the key of a call with a hash of the credentials, the sessions with the leases of their devices and a callback that closes them, and none of it
/// is a contract a package could keep. The public surface over the pool is the set of its options (<see cref="ConnectBuilderExtensions.UpdateSessionPool"/>); the interface only lets the client and its tests work with the
/// pool without naming the class.
/// </para>
/// </remarks>
internal interface IPooledSessions : IAsyncDisposable
{
	/// <summary>Builds the key of a call.</summary>
	/// <param name="device">The device the call resolved to.</param>
	/// <param name="connection">The connection of the call, with its credentials.</param>
	/// <returns>The key.</returns>
	PoolKey KeyOf(ResolvedDevice device, DeviceConnectionOptions connection);

	/// <summary>Gives a call a session for a key: a pooled one that passes the health check, else a new one.</summary>
	/// <param name="key">What the call needs.</param>
	/// <param name="openFresh">Opens a new session and takes the device slot for it; it leaves nothing open when it fails.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The session; give it back with <see cref="ReleaseAsync"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<PooledSession> AcquireAsync(PoolKey key, Func<CancellationToken, Task<(DeviceLease Lease, DeviceSession Session)>> openFresh, CancellationToken cancellationToken);

	/// <summary>Takes a session back from a call.</summary>
	/// <param name="pooled">The session.</param>
	/// <param name="succeeded">Whether the call ended well; a session that a failed call used is closed.</param>
	/// <returns>A task that completes when the session is pooled or closed. It never throws.</returns>
	ValueTask ReleaseAsync(PooledSession pooled, bool succeeded);

	/// <summary>Gets whether the pool keeps an idle session of a device.</summary>
	/// <param name="identity">The identity of the device, in any case.</param>
	/// <returns><see langword="true"/> when at least one idle session of the device is pooled now.</returns>
	bool HasIdleSessionsOf(string identity);

	/// <summary>Closes the idle sessions of a device, for a caller that does not use the pool and was refused a slot of the device.</summary>
	/// <param name="identity">The identity of the device, in any case.</param>
	/// <returns>A task that completes when the idle sessions of the device are closed. It never throws.</returns>
	ValueTask CloseIdleSessionsOfAsync(string identity);
}
