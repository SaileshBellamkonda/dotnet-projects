// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// A session that the pool manages, with the device slot it holds.
/// </summary>
/// <remarks>
/// <para>
/// The pool owns the slot of its sessions: <see cref="Lease"/> is released only when the session is closed, whether it sits idle in the pool or is handed to a call. A call that has the session may run on
/// <see cref="Session"/> and must hand it back with <see cref="SessionPool.ReleaseAsync"/>.
/// </para>
/// </remarks>
/// <param name="session">The session.</param>
/// <param name="lease">The device slot of the session.</param>
/// <param name="key">What the session can serve.</param>
/// <param name="createdAt">The timestamp of the connect, on the clock of the pool.</param>
internal sealed class PooledSession(DeviceSession session, DeviceLease lease, PoolKey key, long createdAt)
{
	/// <summary>Gets the session.</summary>
	/// <value>The session; the pool closes it, so a call must not dispose it.</value>
	internal DeviceSession Session { get; } = session;

	/// <summary>Gets the device slot of the session.</summary>
	/// <value>The lease; the pool releases it when the session is closed.</value>
	internal DeviceLease Lease { get; } = lease;

	/// <summary>Gets what the session can serve.</summary>
	/// <value>The key.</value>
	internal PoolKey Key { get; } = key;

	/// <summary>Gets the timestamp of the connect, on the clock of the pool.</summary>
	/// <value>A timestamp of the <see cref="TimeProvider"/> of the pool.</value>
	internal long CreatedAt { get; } = createdAt;

	/// <summary>Gets or sets the timestamp at which the session was last returned to the pool.</summary>
	/// <value>Zero while the session is out of the pool.</value>
	internal long IdleSince { get; set; }

	/// <summary>Gets or sets what watches the lease of the session while it is idle.</summary>
	/// <value>The registration of the pool on <see cref="DeviceLease.LostToken"/>; the default while the session was never pooled.</value>
	internal CancellationTokenRegistration LostRegistration { get; set; }
}
