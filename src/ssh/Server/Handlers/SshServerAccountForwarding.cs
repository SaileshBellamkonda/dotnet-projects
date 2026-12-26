// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The network process's side of an endpoint of a session on a server with operating system accounts: the monitor judges
/// the request and has the process of the account listen, and this opens a channel to the client for each connection.
/// </summary>
/// <remarks>Specification: RFC 4254 section 6.3; RFC 9987 section 7.</remarks>
internal sealed class SshServerAccountForwarding(SshServerConnection server, ISshAccountForwarding forwarding)
	: ISshChannelRequestHandler
{
	public string ChannelType => SshChannelTypes.SESSION;

	public string RequestName => forwarding.RequestName;

	public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		// Anywhere but in a network process nothing is made: the server does not listen itself.
		if (server.Authority is not SshRemoteAuthority remote
			|| !forwarding.TryRead(request.Data, out SshAccountForwardingRequest? asked)
			|| await remote.ForwardSessionAsync(channel, forwarding, request.Data, cancellationToken).ConfigureAwait(false)
				is not { } listener)
		{
			return false;
		}

		ISshConnection connection = channel.Connection;
		remote.StartAccepting(listener, (open, stream, closing) => CarryAsync(connection, remote, asked, open, stream, closing));

		return true;
	}

	private async Task CarryAsync(
		ISshConnection connection,
		SshRemoteAuthority remote,
		SshAccountForwardingRequest asked,
		SshForwardingOpen open,
		SshAuthorityStreamId stream,
		CancellationToken closing)
	{
		SshForwardingEndpoint? originator = open.Originator.Address.Length == 0 ? null : open.Originator;
		SshAuthorityStreamConnection accepted = new(remote, stream, originator);
		ISshChannel channel = await connection
			.OpenChannelAsync(asked.ChannelType, new SshChannelOptions { Data = asked.OpenData(originator), IsForwarding = true }, closing)
			.ConfigureAwait(false);

		await using (accepted.ConfigureAwait(false))
		await using (channel.ConfigureAwait(false))
		{
			await SshDuplexRelay
				.RelayAsync(channel, accepted, Timeout.InfiniteTimeSpan, server.Settings.TimeProvider, closing)
				.ConfigureAwait(false);
		}
	}
}
