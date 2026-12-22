// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// Chooses the algorithms from the two SSH_MSG_KEXINIT messages.
/// </summary>
/// <remarks>
/// <para>
/// The client's order decides. The registry says what a method needs of the host key and what a host key algorithm can
/// do. Names the registry does not hold, the markers included, are never chosen.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1; RFC 8308 section 2.2.
/// </para>
/// </remarks>
public static class SshNegotiator
{
	/// <summary>Chooses the algorithms.</summary>
	/// <param name="client">The client's message.</param>
	/// <param name="server">The server's message.</param>
	/// <param name="registry">The algorithms of this side.</param>
	/// <returns>The choice.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="SshNegotiationException">
	/// Thrown with <see cref="SshDisconnectReason.KeyExchangeFailed"/> when a category has no common entry.
	/// </exception>
	public static SshNegotiationResult Negotiate(SshKeyExchangeInit client, SshKeyExchangeInit server, ISshRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(server);
		ArgumentNullException.ThrowIfNull(registry);

		(string keyExchange, string hostKey) = Method(client, server, registry);
		(string cipherOut, string? macOut) = Protection(client.EncryptionClientToServer, server.EncryptionClientToServer, client.MacClientToServer, server.MacClientToServer, registry);
		(string cipherIn, string? macIn) = Protection(client.EncryptionServerToClient, server.EncryptionServerToClient, client.MacServerToClient, server.MacServerToClient, registry);

		return new SshNegotiationResult
		{
			Algorithms = new SshNegotiatedAlgorithms
			{
				KeyExchange = keyExchange,
				HostKey = hostKey,
				CipherClientToServer = cipherOut,
				CipherServerToClient = cipherIn,
				MacClientToServer = macOut,
				MacServerToClient = macIn,
				CompressionClientToServer = Compression(client.CompressionClientToServer, server.CompressionClientToServer, registry),
				CompressionServerToClient = Compression(client.CompressionServerToClient, server.CompressionServerToClient, registry),
			},
			IsGuessRight = client.KeyExchangeAlgorithms[0] == server.KeyExchangeAlgorithms[0]
				&& client.ServerHostKeyAlgorithms[0] == server.ServerHostKeyAlgorithms[0],
		};
	}

	/// <summary>Chooses the method and the host key algorithm together, as the method decides what the key must do.</summary>
	private static (string KeyExchange, string HostKey) Method(SshKeyExchangeInit client, SshKeyExchangeInit server, ISshRegistry registry)
	{
		// The peer chose the length of its lists and can repeat names in them, so each list is walked once.
		HashSet<string> serverHostKeys = new(server.ServerHostKeyAlgorithms, StringComparer.Ordinal);
		List<ISshPublicKeyAlgorithm> hostKeys = [];

		foreach (string name in client.ServerHostKeyAlgorithms.Distinct(StringComparer.Ordinal))
		{
			if (serverHostKeys.Contains(name) && registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm))
			{
				hostKeys.Add(algorithm);
			}
		}

		HashSet<string> serverMethods = new(server.KeyExchangeAlgorithms, StringComparer.Ordinal);
		SshAlgorithmCategory missing = SshAlgorithmCategory.KeyExchange;

		foreach (string name in client.KeyExchangeAlgorithms)
		{
			if (!serverMethods.Contains(name) || !registry.KeyExchanges.TryGet(name, out ISshKeyExchangeAlgorithm? method))
			{
				continue;
			}

			SshHostKeyCapabilities needed = method.RequiredHostKeyCapabilities;

			foreach (ISshPublicKeyAlgorithm hostKey in hostKeys)
			{
				if ((hostKey.Capabilities & needed) == needed)
				{
					return (name, hostKey.Name);
				}
			}

			missing = SshAlgorithmCategory.HostKey;
		}

		throw NoMatch(missing);
	}

	private static (string Cipher, string? Mac) Protection(
		IReadOnlyList<string> clientCiphers,
		IReadOnlyList<string> serverCiphers,
		IReadOnlyList<string> clientMacs,
		IReadOnlyList<string> serverMacs,
		ISshRegistry registry)
	{
		string name = First(clientCiphers, serverCiphers, candidate => registry.Ciphers.TryGet(candidate, out _))
			?? throw NoMatch(SshAlgorithmCategory.Cipher);
		_ = registry.Ciphers.TryGet(name, out ISshCipherAlgorithm? cipher);

		if (cipher!.MacMode == SshCipherMacMode.Integrated)
		{
			return (name, null);
		}

		string mac = First(clientMacs, serverMacs, candidate => registry.Macs.TryGet(candidate, out _) || IsOwnMac(registry, candidate))
			?? throw NoMatch(SshAlgorithmCategory.Mac);
		bool consistent = cipher.MacMode == SshCipherMacMode.IntegratedSameName ? mac == name : !IsOwnMac(registry, mac);

		return consistent ? (name, mac) : throw NoMatch(SshAlgorithmCategory.Mac);
	}

	private static string Compression(IReadOnlyList<string> client, IReadOnlyList<string> server, ISshRegistry registry) =>
		First(client, server, candidate => registry.Compressions.TryGet(candidate, out _)) ?? throw NoMatch(SshAlgorithmCategory.Compression);

	private static bool IsOwnMac(ISshRegistry registry, string name) =>
		registry.Ciphers.TryGet(name, out ISshCipherAlgorithm? cipher) && cipher.MacMode == SshCipherMacMode.IntegratedSameName;

	private static string? First(IReadOnlyList<string> client, IReadOnlyList<string> server, Func<string, bool> known)
	{
		HashSet<string> offered = new(server, StringComparer.Ordinal);

		return client.FirstOrDefault(name => offered.Contains(name) && known(name));
	}

	private static SshNegotiationException NoMatch(SshAlgorithmCategory category) => new($"The two sides have no {category} algorithm in common.")
	{
		Category = category,
		DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
		Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
	};
}
