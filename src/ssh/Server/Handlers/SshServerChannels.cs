// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The channel types one server connection takes: those of the consumer, then sessions and the targets of the forwarding
/// protocols, unless a consumer handles them.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.1, 6.1 and 7.2.</remarks>
internal static class SshServerChannels
{
	public static IReadOnlyList<ISshChannelHandler> Create(SshServerConnection server)
	{
		List<ISshChannelHandler> handlers = [.. server.Settings.ChannelHandlers];

		if (!handlers.Exists(static handler => handler.ChannelType == SshChannelTypes.SESSION))
		{
			handlers.Add(new SshServerSessionChannel(server));
		}

		foreach ((ISshForwardingProtocol protocol, ISshForwardingConnector _) in server.Settings.Forwardings)
		{
			if (!handlers.Exists(handler => handler.ChannelType == protocol.DirectChannelType))
			{
				handlers.Add(new SshServerForwardingChannel(server, protocol));
			}
		}

		return [.. handlers.Select(handler => new SshAuthorizedChannelHandler(server, handler))];
	}
}

/// <summary>A session channel, which lasts until the program it was asked for has ended or the channel closed.</summary>
/// <remarks>Specification: RFC 4254 sections 6.1 and 6.5.</remarks>
internal sealed class SshServerSessionChannel(SshServerConnection server) : ISshChannelHandler
{
	public string ChannelType => SshChannelTypes.SESSION;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		// In a network process the monitor opens the session, or refuses the channel.
		if (server.Authority is SshRemoteAuthority remote)
		{
			await remote.PrepareSessionAsync(cancellationToken).ConfigureAwait(false);
		}

		SshServerSessionRun run = new(server);
		ISshChannel channel;

		try
		{
			channel = await request
				.AcceptAsync(new SshChannelOptions { RequestHandlers = run.Handlers }, cancellationToken)
				.ConfigureAwait(false);
		}
		catch
		{
			run.Abandon();

			throw;
		}
		await run.RunAsync(channel, cancellationToken).ConfigureAwait(false);
	}
}
