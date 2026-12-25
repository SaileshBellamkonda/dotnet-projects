// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// A connection that is lent from a pool.
/// </summary>
/// <remarks>
/// <para>
/// Disposing the lease gives the connection back. The holder does not dispose or disconnect the connection. The pool
/// disconnects it while it is held when it finds its host key revoked for another caller.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshConnectionLease : IAsyncDisposable
{
	/// <summary>Gets the connection.</summary>
	/// <value>The connection, which is not used after the lease is disposed.</value>
	/// <exception cref="ObjectDisposedException">Thrown when the lease was disposed.</exception>
	ISshConnection Connection { get; }
}
