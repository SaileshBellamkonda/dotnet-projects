// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Connects a client to a server that is reached through jump hosts.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public static class SshJumpClientExtensions
{
	/// <summary>Connects to a target through one jump host after the other.</summary>
	/// <param name="client">The client that makes each connection of the route.</param>
	/// <param name="jumpHosts">The jump hosts, the first one first. Each is verified and authenticated to with its own values.</param>
	/// <param name="target">The server to reach from the last jump host.</param>
	/// <param name="options">The settings of the route; <see langword="null"/> keeps the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the connection to the target. Disposing it closes the whole route.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, the route has no jump host or it has more than
	/// <see cref="SshJumpOptions.MaximumHops"/>.
	/// </exception>
	/// <exception cref="SshJumpException">Thrown when a server of the route cannot be reached, is not trusted or refuses the user.</exception>
	/// <remarks>
	/// <para>
	/// The connection to each server after the first runs inside a <c>direct-tcpip</c> channel of the one before, so a
	/// jump host carries only what is encrypted between this client and the next server. No credential of one server is
	/// sent to another.
	/// </para>
	/// </remarks>
	public static ValueTask<ISshConnection> ConnectThroughAsync(
		this ISshClient client,
		IReadOnlyList<SshConnectionIdentity> jumpHosts,
		SshConnectionIdentity target,
		SshJumpOptions? options = null,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
