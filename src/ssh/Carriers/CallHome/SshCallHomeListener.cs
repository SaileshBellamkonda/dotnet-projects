// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The client's side of call home: it takes the connections that servers open, runs the SSH client over them and
/// authenticates to the servers it knows.
/// </summary>
/// <remarks>
/// <para>
/// Only the roles of TCP are turned around. The server still presents its host key, and the client checks it before it
/// offers any credential.
/// </para>
/// <para>
/// Specification: RFC 8071 sections 1.4, 3.1 and 5.
/// </para>
/// </remarks>
public sealed class SshCallHomeListener : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshCallHomeListener"/> class.</summary>
	/// <param name="options">The servers that may call and the limits.</param>
	/// <param name="client">The client that runs each connection.</param>
	/// <param name="carriers">Where connections arrive; the listener takes it over.</param>
	/// <exception cref="ArgumentException">Thrown when a server entry has no host trust.</exception>
	public SshCallHomeListener(SshCallHomeListenerOptions options, ISshClient client, ISshCallHomeCarrierListener carriers) => throw new NotImplementedException();

	/// <summary>Gets the address that is listened on.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public EndPoint? LocalEndPoint => throw new NotImplementedException();

	/// <summary>Starts taking connections, so that the limits apply from then on.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask StartAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Waits for the next caller that completed its key exchange.</summary>
	/// <remarks>
	/// A caller that is closed before its key exchange completed, by a limit or by what it sent, is logged and not
	/// reported here. A failure that is reported concerns that caller only, and the call can be made again.
	/// </remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authenticated connection.</returns>
	/// <exception cref="SshHostKeyException">
	/// Thrown when the key of the caller belongs to no registered server, as an
	/// <see cref="SshHostKeyChangedException"/> when a server is registered with another key.
	/// </exception>
	/// <exception cref="SshException">Thrown when the caller refuses the credentials or its connection is lost.</exception>
	public ValueTask<SshCallHomeConnection> AcceptAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
