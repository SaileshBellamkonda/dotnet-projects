// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// A place that takes connections to be forwarded.
/// </summary>
/// <remarks>
/// <para>
/// Disposing it stops listening. It is disposed when its forwarding is cancelled and when its connection ends.
/// Connections already taken stay open.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public interface ISshForwardingListener : IAsyncDisposable
{
	/// <summary>Gets the place it listens on.</summary>
	/// <value>With the port it actually has, also when one was to be chosen.</value>
	SshForwardingEndpoint Binding { get; }

	/// <summary>Waits for the next connection.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed, a pending call included.</exception>
	ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default);
}
