// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using System.Text;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// The identification exchange, with what an extension adds to it.
// Specification: RFC 4253 section 4.2; draft-gutmann-ssh-preauth-06 section 3.
public sealed partial class SshTransport
{
	private byte[] _ownLine;

	// Set while an extension has not let the peer in: nothing of the packet protocol may reach it.
	private volatile bool _withholding;

	private async ValueTask IdentifyAsync()
	{
		ISshIdentificationExtension? extension = _options.Extensions.OfType<ISshIdentificationExtension>().SingleOrDefault();

		if (extension is null)
		{
			await SendIdentificationAsync().ConfigureAwait(false);
			await ReceiveIdentificationAsync().ConfigureAwait(false);

			return;
		}

		_withholding = true;
		ISshIdentificationHandshake handshake = await AskAsync(() => ValueTask.FromResult(extension.CreateHandshake())).ConfigureAwait(false);

		if (IsServer)
		{
			await PutCommentAsync(handshake, peer: null).ConfigureAwait(false);
			await SendIdentificationAsync().ConfigureAwait(false);
			await ReceiveIdentificationAsync().ConfigureAwait(false);
			await RequireAcceptedAsync(handshake).ConfigureAwait(false);
		}
		else
		{
			await ReceiveIdentificationAsync().ConfigureAwait(false);
			await RequireAcceptedAsync(handshake).ConfigureAwait(false);
			await PutCommentAsync(handshake, PeerIdentification).ConfigureAwait(false);
			await SendIdentificationAsync().ConfigureAwait(false);
		}

		_withholding = false;
	}

	private async ValueTask SendIdentificationAsync()
	{
		IEnumerable<string> earlier = (_options as SshServerTransportOptions)?.PreIdentificationLines ?? [];

		await SshIdentificationExchange
			.SendAsync(_output, [.. earlier, Encoding.ASCII.GetString(_ownLine)], _lifetime.Token)
			.ConfigureAwait(false);
	}

	private async ValueTask ReceiveIdentificationAsync()
	{
		SshClientTransportOptions? client = _options as SshClientTransportOptions;
		Action<string>? listener = client is null
			? null
			: line => client.PreIdentificationLineListener?.Invoke(SshPeerText.ForTerminal(line));
		_peerLine = await SshIdentificationExchange.ReceiveAsync(_input, _options.Limits, listener, _lifetime.Token).ConfigureAwait(false);
		PeerIdentification = SshIdentification.Parse(_peerLine, fromServer: client is not null);
		SshTransportLog.PeerIdentified(_options.Logger, ForLog(SshPeerTextKind.SoftwareVersion, PeerIdentification.SoftwareVersion));
	}

	// An extension is a plug-in, and may block: it has the handshake time and no more.
	private Task<T> AskAsync<T>(Func<ValueTask<T>> ask) =>
		Task.Run(() => ask().AsTask(), _lifetime.Token).WaitAsync(_lifetime.Token);

	private async ValueTask PutCommentAsync(ISshIdentificationHandshake handshake, SshIdentification? peer)
	{
		string? entry = await AskAsync(() => handshake.GetCommentAsync(peer, _lifetime.Token)).ConfigureAwait(false);

		if (entry is null)
		{
			return;
		}

		SshIdentification own = _options.Identification ?? LibraryIdentification();
		string comments = own.Comments is null ? entry : $"{entry},{own.Comments}";

		// The constructor holds the line to printable characters and to its length.
		_ownLine = Encoding.ASCII.GetBytes(new SshIdentification(own.SoftwareVersion, comments).ToLine());
	}

	private async ValueTask RequireAcceptedAsync(ISshIdentificationHandshake handshake)
	{
		SshIdentification peer = PeerIdentification!;

		if (!await AskAsync(() => handshake.AcceptsAsync(peer, _lifetime.Token)).ConfigureAwait(false))
		{
			const SshDisconnectReason REASON = SshDisconnectReason.ProtocolError;

			throw new SshIdentificationRefusedException("The identification of the peer was not accepted.")
			{
				DisconnectReason = REASON,
				Disconnect = new SshDisconnect { Reason = REASON, Description = Explain(REASON), SentByPeer = false },
			};
		}
	}
}
