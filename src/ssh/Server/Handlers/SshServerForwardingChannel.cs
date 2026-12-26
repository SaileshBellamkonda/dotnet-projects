// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The channel that a forwarding protocol opens to a target. The authority of the connection decides whether the target
/// is connected to, and owns what is connected; this side carries what passes between.
/// </summary>
/// <remarks>Specification: RFC 4254 section 7.2.</remarks>
internal sealed class SshServerForwardingChannel(SshServerConnection server, ISshForwardingProtocol protocol) : ISshChannelHandler
{
	// How long a client may stay silent after the target has sent all it has. TCP does not tell a target that closed from
	// one that only stopped sending, so without this a channel whose client waits would stay open.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	public string ChannelType => protocol.DirectChannelType;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		SshForwardingOpen open = Decode(request.Data);
		SshAuthorityStreamId stream = await server.Authority
			.ConnectAsync(request.Connection, ChannelType, open, cancellationToken)
			.ConfigureAwait(false);
		SshAuthorityStreamConnection connected = new(server.Authority, stream, originator: null);

		await using (connected.ConfigureAwait(false))
		{
			ISshChannel channel = await request.AcceptAsync(new SshChannelOptions { IsForwarding = true }, cancellationToken).ConfigureAwait(false);
			await SshDuplexRelay.RelayAsync(channel, connected, Linger, server.Settings.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A protocol of a consumer refuses what it cannot read.")]
	private SshForwardingOpen Decode(ReadOnlyMemory<byte> data)
	{
		try
		{
			return protocol.DecodeChannelOpen(data.Span);
		}
		catch (Exception)
		{
			throw new SshChannelOpenException("The forwarding was refused.")
			{
				FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
			};
		}
	}
}
