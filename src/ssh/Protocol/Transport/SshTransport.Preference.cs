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
	private const int LONGEST_NAME = 64;

	// Of the first exchange, which the negotiations of other extensions follow.
	private bool _serverOrderFirst;

	private ISshAlgorithmPreference? Preference => _options.Extensions.OfType<ISshAlgorithmPreference>().SingleOrDefault();

	// Copies, so that an extension cannot change what is negotiated.
	private bool ServerOrderApplies(SshKeyExchangeInit client, SshKeyExchangeInit server) =>
		Preference?.ServerOrderApplies([.. client.KeyExchangeAlgorithms], [.. server.KeyExchangeAlgorithms]) ?? false;

	// The name an extension adds, which must not pass for a method, a marker or another indicator.
	private IReadOnlyList<string> PreferenceIndicator()
	{
		if (Preference?.GetIndicator(IsServer) is not { } name)
		{
			return [];
		}

		return name.Length is > 0 and <= LONGEST_NAME
			&& !name.AsSpan().ContainsAnyExceptInRange('!', '~')
			&& !name.Contains(',', StringComparison.Ordinal)
			&& !SshStrictKeyExchange.IsMarker(name)
			&& !SshExtensionInfo.IsIndicator(name)
			&& !_options.Registry.KeyExchanges.TryGet(name, out _)
				? [name]
				: throw new SshException("The indicator of an algorithm preference is no name it may send.")
				{
					DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
				};
	}
}
