// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.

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

		return Negotiate(client, server, registry, SshStrictKeyExchange.IsAgreed(client, server));
	}

	/// <summary>Chooses the algorithms of an exchange on a connection whose first exchange fixed strictness.</summary>
	internal static SshNegotiationResult Negotiate(
		SshKeyExchangeInit client,
		SshKeyExchangeInit server,
		ISshRegistry registry,
		bool strict,
		bool serverOrder = false)
	{
		// The first side's order decides; what can be chosen is the same either way.
		(SshKeyExchangeInit leading, SshKeyExchangeInit following) = serverOrder ? (server, client) : (client, server);
		(string keyExchange, string hostKey) = Method(leading, following, registry);
		(string cipherOut, string? macOut) = Protection(leading.EncryptionClientToServer, following.EncryptionClientToServer, leading.MacClientToServer, following.MacClientToServer, registry);
		(string cipherIn, string? macIn) = Protection(leading.EncryptionServerToClient, following.EncryptionServerToClient, leading.MacServerToClient, following.MacServerToClient, registry);

		// Choosing another cipher instead would differ from what the peer chooses, so the exchange fails.
		if (!strict && (NeedsStrict(registry, cipherOut) || NeedsStrict(registry, cipherIn)))
		{
			throw NoMatch(SshAlgorithmCategory.Cipher, "The chosen cipher is safe only with strict key exchange, which the peer does not offer.");
		}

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
				CompressionClientToServer = Compression(leading.CompressionClientToServer, following.CompressionClientToServer, registry),
				CompressionServerToClient = Compression(leading.CompressionServerToClient, following.CompressionServerToClient, registry),
			},
			IsGuessRight = client.KeyExchangeAlgorithms[0] == server.KeyExchangeAlgorithms[0]
				&& client.ServerHostKeyAlgorithms[0] == server.ServerHostKeyAlgorithms[0]
				&& keyExchange == client.KeyExchangeAlgorithms[0]
				&& hostKey == client.ServerHostKeyAlgorithms[0],
		};
	}

	/// <summary>The host key algorithm with no key (RFC 4462 section 5).</summary>
	internal const string NULL_HOST_KEY = "null";

	/// <summary>
	/// Says whether a method can run without a host key: it proves the server itself and needs nothing of a key. Only
	/// such a method is matched with <see cref="NULL_HOST_KEY"/>, whatever either side lists.
	/// </summary>
	internal static bool RunsWithoutHostKey(ISshKeyExchangeAlgorithm method) =>
		method.ServerProof == SshServerProof.Method && method.RequiredHostKeyCapabilities == SshHostKeyCapabilities.None;

	/// <summary>Chooses the method and the host key algorithm together, as the method decides what the key must do.</summary>
	// The order of the first message decides, which is the client's unless an extension says the server's.
	private static (string KeyExchange, string HostKey) Method(SshKeyExchangeInit leading, SshKeyExchangeInit following, ISshRegistry registry)
	{
		// The peer chose the length of its lists and can repeat names in them, so each list is walked once.
		HashSet<string> otherHostKeys = new(following.ServerHostKeyAlgorithms, StringComparer.Ordinal);
		List<ISshPublicKeyAlgorithm> hostKeys = [];

		foreach (string name in leading.ServerHostKeyAlgorithms.Distinct(StringComparer.Ordinal))
		{
			// An algorithm registered under the name of no key would pass for a key.
			if (name != NULL_HOST_KEY && otherHostKeys.Contains(name) && registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm))
			{
				hostKeys.Add(algorithm);
			}
		}

		bool withoutHostKey = otherHostKeys.Contains(NULL_HOST_KEY) && leading.ServerHostKeyAlgorithms.Contains(NULL_HOST_KEY);
		HashSet<string> otherMethods = new(following.KeyExchangeAlgorithms, StringComparer.Ordinal);
		SshAlgorithmCategory missing = SshAlgorithmCategory.KeyExchange;

		foreach (string name in leading.KeyExchangeAlgorithms)
		{
			if (SshStrictKeyExchange.IsMarker(name) || SshExtensionInfo.IsIndicator(name) || !otherMethods.Contains(name) || !registry.KeyExchanges.TryGet(name, out ISshKeyExchangeAlgorithm? method))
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

			if (withoutHostKey && RunsWithoutHostKey(method))
			{
				return (name, NULL_HOST_KEY);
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
		// Gap ALG-G16.
		bool consistent = cipher.MacMode == SshCipherMacMode.IntegratedSameName ? mac == name : !IsOwnMac(registry, mac);

		return consistent ? (name, mac) : throw NoMatch(SshAlgorithmCategory.Mac);
	}

	private static string Compression(IReadOnlyList<string> client, IReadOnlyList<string> server, ISshRegistry registry) =>
		First(client, server, candidate => registry.Compressions.TryGet(candidate, out _)) ?? throw NoMatch(SshAlgorithmCategory.Compression);

	private static bool NeedsStrict(ISshRegistry registry, string cipherName) =>
		registry.Ciphers.TryGet(cipherName, out ISshCipherAlgorithm? cipher) && cipher.RequiresStrictKeyExchange;

	private static bool IsOwnMac(ISshRegistry registry, string name) =>
		registry.Ciphers.TryGet(name, out ISshCipherAlgorithm? cipher) && cipher.MacMode == SshCipherMacMode.IntegratedSameName;

	private static string? First(IReadOnlyList<string> client, IReadOnlyList<string> server, Func<string, bool> known)
	{
		HashSet<string> offered = new(server, StringComparer.Ordinal);

		return client.FirstOrDefault(name => offered.Contains(name) && known(name));
	}

	internal static SshNegotiationException NoMatch(SshAlgorithmCategory category, string? message = null) =>
		new(message ?? $"The two sides have no {category} algorithm in common.")
		{
			Category = category,
			// Gap TRN-G30.
			DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
			Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
		};
}
