// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// What the transport writes to its log. No record holds a key, a password or a payload; text of the peer is cut and
// escaped before it gets here. Specification: RFC 4251 sections 9.2 and 9.3.
public sealed partial class SshTransport
{
	private const int LOGGED_TEXT_LENGTH = 200;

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
