// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The listen and cancel requests of one connection, decoded for its authority, and the channels that carry what the
/// authority accepts.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 7.1 and 7.2.</remarks>
internal sealed class SshServerForwardingListeners(SshServerConnection server)
{
	/// <summary>Adds the listen and cancel requests of the forwarding protocols that no other handler takes.</summary>
	public IReadOnlyList<ISshGlobalRequestHandler> Handlers(IEnumerable<ISshGlobalRequestHandler> others)
	{
		List<ISshGlobalRequestHandler> handlers = [.. others];

		foreach ((ISshForwardingProtocol protocol, ISshForwardingListenerFactory _) in server.Settings.ForwardingListeners)
		{
			Add(new Asked(protocol.ListenRequestName, (connection, data, cancellationToken) => ListenAsync(connection, protocol, data, cancellationToken)));
			Add(new Asked(protocol.CancelRequestName, (_, data, _) => CancelAsync(protocol, data)));
		}

		return handlers;

		void Add(ISshGlobalRequestHandler handler)
		{
			if (!handlers.Exists(other => other.RequestName == handler.RequestName))
			{
				handlers.Add(handler);
			}
		}
	}

	private async ValueTask<SshRequestReply> ListenAsync(
		ISshConnection connection,
		ISshForwardingProtocol protocol,
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken)
	{
		SshForwardingEndpoint requested = protocol.DecodeBinding(data.Span);

		// Refused before anybody is asked. With a network process the monitor, which drains, refuses it.
		if (server.Draining)
		{
			await SshAuthorityForwarding.DeniedAsync(server, "listen", requested, cancellationToken).ConfigureAwait(false);

			return Refused;
		}

		SshAuthorityListener? listener = await server.Authority
			.ListenAsync(connection, protocol.Name, requested, cancellationToken)
			.ConfigureAwait(false);

		if (listener is null)
		{
			return Refused;
		}

		ReadOnlyMemory<byte> reply = protocol.EncodeListenReply(requested, listener.Binding);
		server.Authority.StartAccepting(listener, (open, stream, closing) => CarryAsync(connection, protocol, open, stream, closing));

		return new SshRequestReply(true, reply);
	}

	private async ValueTask<SshRequestReply> CancelAsync(ISshForwardingProtocol protocol, ReadOnlyMemory<byte> data) =>
		await server.Authority.CancelListenAsync(protocol.Name, protocol.DecodeBinding(data.Span)).ConfigureAwait(false)
			? new SshRequestReply(true, default)
			: Refused;

	private static SshRequestReply Refused => new(false, default);

	private async Task CarryAsync(
		ISshConnection connection,
		ISshForwardingProtocol protocol,
		SshForwardingOpen open,
		SshAuthorityStreamId stream,
		CancellationToken closing)
	{
		// Closing the stream is this side's once it has the channel; the authority closes what never got one.
		SshAuthorityStreamConnection accepted = new(server.Authority, stream, open.Originator);
		ISshChannel channel = await connection
			.OpenChannelAsync(
				protocol.ForwardedChannelType,
				new SshChannelOptions { Data = protocol.EncodeChannelOpen(open), IsForwarding = true },
				closing)
			.ConfigureAwait(false);

		await using (accepted.ConfigureAwait(false))
		await using (channel.ConfigureAwait(false))
		{
			await SshDuplexRelay
				.RelayAsync(channel, accepted, Timeout.InfiniteTimeSpan, server.Settings.TimeProvider, closing)
				.ConfigureAwait(false);
		}
	}

	private sealed class Asked(
		string requestName,
		Func<ISshConnection, ReadOnlyMemory<byte>, CancellationToken, ValueTask<SshRequestReply>> answer) : ISshGlobalRequestHandler
	{
		public string RequestName => requestName;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			answer(connection, request.Data, cancellationToken);
	}
}
