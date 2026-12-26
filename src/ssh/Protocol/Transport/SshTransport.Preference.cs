// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.
#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

// Whose order of algorithms decides, where an extension can say the server's.
// Specification: draft-bider-ssh-server-algs-00 sections 3, 4 and 7.
public sealed partial class SshTransport
{
	// Of the first exchange, which the negotiations of other extensions follow.
	private bool _serverOrderFirst;

	private ISshAlgorithmPreference? Preference => _options.Extensions.OfType<ISshAlgorithmPreference>().SingleOrDefault();

	private bool ServerOrderApplies(SshKeyExchangeInit client, SshKeyExchangeInit server) =>
		SshKexInitOffer.ServerOrderApplies(_options, client, server);
}
