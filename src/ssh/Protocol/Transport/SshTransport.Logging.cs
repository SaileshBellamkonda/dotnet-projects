// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// What the transport writes to its log. No record holds a key, a password or a payload; text of the peer is given to
// the filters, cut and escaped before it gets here. Specification: RFC 4251 sections 9.2 and 9.3.
public sealed partial class SshTransport
{
	private const int LOGGED_TEXT_LENGTH = 200;

	private bool _peerTextFilterFailed;

	private string ForLog(SshPeerTextKind kind, string text) => ForLog(Filtered(kind, text));

	// A filter that fails drops the text: neither the connection nor the log gets to see what it was given.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A filter is a plug-in; one that fails must not end the connection.")]
	private string Filtered(SshPeerTextKind kind, string text)
	{
		string? filtered = text;

		try
		{
			for (int index = 0; index < _options.PeerTextFilters.Count && filtered is not null; index++)
			{
				filtered = _options.PeerTextFilters[index].Filter(kind, filtered);
			}
		}
		catch (Exception exception)
		{
			// Once a connection: a peer chooses how often there is something to filter.
			if (!_peerTextFilterFailed)
			{
				_peerTextFilterFailed = true;
				// The type alone: the message of the exception may quote the text.
				SshTransportLog.PeerTextFilterFailed(_options.Logger, exception.GetType().Name);
			}

			return string.Empty;
		}

		return filtered ?? string.Empty;
	}

	// Cut first, so that a peer cannot make this side escape and store a packet's worth of text.
	private static string ForLog(string text) =>
		SshPeerText.ForLog(text.Length <= LOGGED_TEXT_LENGTH ? text : string.Concat(text.AsSpan(0, LOGGED_TEXT_LENGTH), "..."));

	private void LogKeys(SshNegotiatedAlgorithms algorithms)
	{
		SshTransportLog.KeysExchanged(_options.Logger, algorithms.KeyExchange, algorithms.HostKey, algorithms.CipherClientToServer, algorithms.CipherServerToClient);

		if (!Protection.HasFlag(SshTransportProtections.Integrity))
		{
			SshTransportLog.NoIntegrity(_options.Logger);
		}

		if (!Protection.HasFlag(SshTransportProtections.Confidentiality))
		{
			SshTransportLog.NoConfidentiality(_options.Logger);
		}
	}
}
