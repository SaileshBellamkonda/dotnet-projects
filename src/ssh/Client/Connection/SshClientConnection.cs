// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A connection of a client, whose channels carry how their program ended.</summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6.10.</remarks>
internal sealed class SshClientConnection(
	ISshConnection inner,
	SshExitReports exits,
	SshPublicKey? hostKey,
	SshClientForwarding forwarding,
	SshClientAudit audit,
	SshHostKeyCheck? trust,
	string serverIdentification,
	SshClientGate gate)
	: ISshReattachingConnection, ISshRemoteForwardingConnection, ISshServerKeySource, ISshServerIdentificationSource, ISshDroppableConnection
{
	/// <summary>Gets the key the server was trusted with when the connection was made.</summary>
	public SshPublicKey? HostKey => hostKey;

	/// <summary>Gets the identification line the server sent.</summary>
	public string ServerIdentification => serverIdentification;

	// The inner connection is one of the protocol library, which can be dropped.
	public bool IsEnded => ((ISshDroppableConnection)inner).IsEnded;

	public SshDisconnect? Disconnection => ((ISshDroppableConnection)inner).Disconnection;

	public bool IsFlowControlled => ((ISshDroppableConnection)inner).IsFlowControlled;

	public ValueTask DropAsync() => ((ISshDroppableConnection)inner).DropAsync();

	/// <summary>Looks up again whether a host key this connection trusted is revoked or rejected by now.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public ValueTask<bool> IsHostKeyRefusedAsync(CancellationToken cancellationToken) =>
		trust?.IsRefusedNowAsync(cancellationToken) ?? ValueTask.FromResult(false);

	public bool IsServer => inner.IsServer;

	public string? UserName => inner.UserName;

	public ReadOnlyMemory<byte> SessionId => inner.SessionId;

	public SshNegotiatedAlgorithms Algorithms => inner.Algorithms;

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => inner.PeerExtensions;

	public Task Closed => inner.Closed;

	public ValueTask<ISshChannel> OpenChannelAsync(
		string channelType,
		SshChannelOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channelType);

		return OpenAsync(channelType, options, judged: true, cancellationToken);
	}

	public ValueTask<ISshChannel> ReattachSessionAsync(string channelType, SshChannelOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channelType);
		ArgumentNullException.ThrowIfNull(options);

		// Copied first: what is checked is what is sent, whatever the caller does with its buffer meanwhile.
		ReadOnlyMemory<byte> data = options.Data.ToArray();

		// No middleware is asked, so nothing gets through here but an attach to a session the server holds, which it gives
		// only to who has the secret of that session.
		if (channelType != SshClientReattach.CHANNEL_TYPE
			|| !options.IsSession
			|| !SshClientReattach.IsAttach(data.Span)
			|| forwarding.TryDescribeConnect(channelType, data, out _, out _))
		{
			throw new ArgumentException("Only an attach to a held session takes one up.", nameof(options));
		}

		return OpenAsync(
			channelType,
			new SshChannelOptions
			{
				Data = data,
				WindowSize = options.WindowSize,
				MaximumPacketSize = options.MaximumPacketSize,
				IsSession = true,
			},
			judged: false,
			cancellationToken);
	}

	// The channels of a forwarding are matched by the connection the handlers were given to, which is the inner one.
	public async ValueTask<ISshRemoteForwarding> ForwardRemoteAsync(
		string protocolName,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken = default)
	{
		string place = $"{binding.Address}:{binding.Port}";

		return await gate.ForwardAsync(
			new SshClientForwardingDescription(forwarding.KindOf(protocolName), SshForwardingOperation.Listen, binding),
			channelType: null,
			() => SshClientGate.DeniedListen(place),
			async token =>
			{
				await audit.DemandAsync(SshAuditEventTypes.FORWARDING, "listen", place, token).ConfigureAwait(false);

				return await forwarding.ForwardAsync(inner, protocolName, binding, target, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);
	}

	// A request that asks the server to listen is one forwarding more, whoever wrote its bytes.
	public async ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!forwarding.TryDescribeListen(request, out SshForwardingKind kind, out SshForwardingEndpoint? binding))
		{
			return await inner.SendGlobalRequestAsync(request, cancellationToken).ConfigureAwait(false);
		}

		string? place = binding is SshForwardingEndpoint asked ? $"{asked.Address}:{asked.Port}" : null;

		return await gate.ForwardAsync(
			new SshClientForwardingDescription(kind, SshForwardingOperation.Listen, binding),
			channelType: null,
			() => SshClientGate.DeniedListen(place),
			async token =>
			{
				await audit.DemandAsync(SshAuditEventTypes.FORWARDING, "listen", place, token).ConfigureAwait(false);

				return await inner.SendGlobalRequestAsync(request, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);
	}

	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => inner.RequestKeyExchangeAsync(cancellationToken);

	public ValueTask DisconnectAsync(
		SshDisconnectReason reason = SshDisconnectReason.ByApplication,
		string? description = null,
		CancellationToken cancellationToken = default) =>
		inner.DisconnectAsync(reason, description, cancellationToken);

	public ValueTask DisposeAsync() => inner.DisposeAsync();

	private async ValueTask<ISshChannel> OpenAsync(
		string channelType,
		SshChannelOptions? options,
		bool judged,
		CancellationToken cancellationToken)
	{
		using Activity? span = SshClientTelemetry.StartChannel(channelType);
		ISshChannel channel;

		try
		{
			channel = judged
				? await JudgedOpenAsync(channelType, options, cancellationToken).ConfigureAwait(false)
				: await RecordedOpenAsync(channelType, options, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			SshClientTelemetry.Fail(span, failure);
			SshClientTelemetry.CountChannel(channelType, failure);

			throw;
		}

		SshClientTelemetry.CountChannel(channelType, failure: null);

		return new SshClientChannel(this, channel, exits.Of(channel), audit, gate);
	}

	private ValueTask<ISshChannel> JudgedOpenAsync(string channelType, SshChannelOptions? options, CancellationToken cancellationToken)
	{
		if (forwarding.TryDescribeConnect(channelType, options?.Data ?? default, out SshForwardingKind kind, out SshForwardingEndpoint? target))
		{
			return gate.ForwardAsync(
				new SshClientForwardingDescription(kind, SshForwardingOperation.Connect, target),
				channelType,
				() => SshClientGate.DeniedChannel(channelType),
				token => RecordedOpenAsync(channelType, options, token),
				cancellationToken);
		}

		return gate.OpenChannelAsync(
			options?.IsSession == true ? SshChannelTypes.SESSION : channelType,
			channelType,
			token => RecordedOpenAsync(channelType, options, token),
			cancellationToken);
	}

	private async ValueTask<ISshChannel> RecordedOpenAsync(string channelType, SshChannelOptions? options, CancellationToken cancellationToken)
	{
		await audit.DemandAsync(SshAuditEventTypes.CHANNEL, action: null, channelType, cancellationToken).ConfigureAwait(false);

		return await inner.OpenChannelAsync(channelType, options, cancellationToken).ConfigureAwait(false);
	}
}
