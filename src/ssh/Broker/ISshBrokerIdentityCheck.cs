// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Checks who is at the other end of the broker endpoint.
/// </summary>
/// <remarks>
/// <para>
/// The built-in check asks the operating system for the user of the other end and for the owner of the endpoint. A check
/// that throws counts as a refusal.
/// </para>
/// <para>
/// The broker and its clients apply the file system rules of a Unix socket themselves (owner, mode, no links, no
/// directory that others can write to), so a replaced check adds to them and cannot relax them.
/// </para>
/// <para>
/// Specification: RFC 9987 section 10.
/// </para>
/// </remarks>
public interface ISshBrokerIdentityCheck
{
	/// <summary>Says whether a client that connected to the broker runs as the current user.</summary>
	/// <param name="connection">
	/// The broker's end of the connection, from which nothing was read yet. The broker acts on nothing the client sent
	/// until the check has passed. A check that has to read before the system can name the client, as on a Windows named
	/// pipe, reads no more than the start of the first message and returns it in
	/// <see cref="SshBrokerPeer.BytesRead"/>. It writes nothing.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is cancelled when the time
	/// for the first message has passed.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what was found.</returns>
	ValueTask<SshBrokerPeer> CheckClientAsync(Stream connection, CancellationToken cancellationToken = default);

	/// <summary>Says whether the broker at the other end of a connected endpoint runs as the current user.</summary>
	/// <param name="connection">
	/// The client's end of the connection. A client calls this before it sends a byte, and the check neither reads nor
	/// writes: the broker says nothing first. On a named pipe it reads the owner of the pipe from the handle.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether it does.</returns>
	ValueTask<bool> CheckBrokerAsync(Stream connection, CancellationToken cancellationToken = default);

	/// <summary>Says whether what stands at an endpoint belongs to the current user, before it is used.</summary>
	/// <param name="endpoint">The path of the socket or the name of the pipe.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns whether it does. A named pipe cannot be checked before it is
	/// opened, so the built-in check returns <see langword="true"/> for one and checks it in
	/// <see cref="CheckBrokerAsync"/>.
	/// </returns>
	ValueTask<bool> IsOwnEndpointAsync(string endpoint, CancellationToken cancellationToken = default);
}
