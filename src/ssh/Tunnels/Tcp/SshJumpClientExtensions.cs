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
	/// <see cref="SshJumpOptions.MaximumHops"/>, a jump host has no <see cref="SshConnectionIdentity.Credentials"/>, or a
	/// server after the first has a <see cref="SshConnectionIdentity.CarrierConnector"/>.
	/// </exception>
	/// <exception cref="SshJumpException">Thrown when a server of the route cannot be reached, is not trusted or refuses the user.</exception>
	/// <remarks>
	/// <para>
	/// The connection to each server after the first runs inside a <c>direct-tcpip</c> channel of the one before, so a
	/// jump host carries only what is encrypted between this client and the next server. No credential of one server is
	/// sent to another: each jump host is offered the credentials of its identity and nothing else, so the authentication
	/// methods registered with the client are never sent to one. The target can use them.
	/// </para>
	/// <para>
	/// The connection to the target owns the route. However it ends, by disposal, a disconnect or a fault, the connections
	/// to the jump hosts are closed. A forwarding and a session work on it as on any connection of the client. It is not
	/// pooled; to pool connections through a jump host, keep a connection to the jump host and give the identity of the
	/// target a <see cref="SshConnectionIdentity.CarrierConnector"/> that opens its channels there.
	/// </para>
	/// </remarks>
	public static ValueTask<ISshConnection> ConnectThroughAsync(
		this ISshClient client,
		IReadOnlyList<SshConnectionIdentity> jumpHosts,
		SshConnectionIdentity target,
		SshJumpOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(jumpHosts);
		ArgumentNullException.ThrowIfNull(target);
		int most = (options ?? new SshJumpOptions()).MaximumHops;

		// A copy, so that what was checked is what is followed.
		SshConnectionIdentity[] route = [.. jumpHosts, target];

		if (route.Length < 2 || route.Length - 1 > most)
		{
			throw new ArgumentException($"A route has 1 to {most} jump hosts.", nameof(jumpHosts));
		}

		if (route.Any(static server => server is null))
		{
			throw new ArgumentException("A server of the route is missing.", nameof(jumpHosts));
		}

		if (route[..^1].Any(static jumpHost => jumpHost.Credentials is null))
		{
			throw new ArgumentException(
				"Each jump host needs credentials of its own: those registered with the client are not sent to one.",
				nameof(jumpHosts));
		}

		if (route[1..].Any(static server => server.CarrierConnector is not null))
		{
			throw new ArgumentException(
				"A server behind a jump host is reached through it, so it cannot have a carrier connector of its own.",
				nameof(jumpHosts));
		}

		return FollowAsync(client, route, cancellationToken);
	}

	// Each server is connected to as any server is, with its own host key check and its own authentication.
	private static async ValueTask<ISshConnection> FollowAsync(
		ISshClient client,
		SshConnectionIdentity[] route,
		CancellationToken cancellationToken)
	{
		ISshConnection? previous = null;

		for (int hop = 1; ; hop++)
		{
			SshConnectionIdentity server = route[hop - 1];
			SshConnectionIdentity reached = previous is null
				? server
				: server with { CarrierConnector = new SshJumpCarrierConnector(previous, hop - 1) };
			ISshConnection connection;

			try
			{
				connection = await client.ConnectAsync(reached, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception failure)
			{
				// A carrier that was opened has closed it already; this closes it when none was.
				if (previous is not null)
				{
					await previous.DisposeAsync().ConfigureAwait(false);
				}

				cancellationToken.ThrowIfCancellationRequested();

				throw new SshJumpException($"The route failed at server {hop} of {route.Length}.", failure)
				{
					Hop = hop,
					HostName = server.HostName,
					Port = server.Port,
				};
			}

			if (hop == route.Length)
			{
				return connection;
			}

			previous = connection;
		}
	}
}
