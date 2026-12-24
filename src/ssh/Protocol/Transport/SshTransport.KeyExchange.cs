// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.
#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// The key exchange, the first one and those after it.
// Specification: RFC 4253 sections 7 to 9; draft-ietf-sshm-strict-kex-03 section 3.
public sealed partial class SshTransport
{
	// The host keys the server has shown, one for each type: it keeps them for as long as the connection lasts.
	private readonly Dictionary<string, byte[]> _serverKeys = new(StringComparer.Ordinal);

	// Set for a client while nothing but the answer to its service request can prove the server.
	private volatile bool _awaitingServerProof;

	/// <summary>
	/// Runs one exchange on the reading flow, from the two KEXINIT messages to NEWKEYS in both directions.
	/// </summary>
	/// <param name="peer">The packet of the peer's KEXINIT.</param>
	private async ValueTask ExchangeKeysAsync(SshPacket peer)
	{
		CountHandshake(peer.Payload.Length);
		byte[] ownInit = PostKexInit();
		ReadOnlyMemory<byte> clientInit = IsServer ? peer.Payload : ownInit;
		ReadOnlyMemory<byte> serverInit = IsServer ? ownInit : peer.Payload;
		SshKeyExchangeInit client = SshKeyExchangeInit.Parse(clientInit.Span);
		SshKeyExchangeInit server = SshKeyExchangeInit.Parse(serverInit.Span);
		bool first = SessionId.IsEmpty;

		if (first)
		{
			AgreeStrictness(client, server, peer.SequenceNumber);
		}

		bool serverOrder = ServerOrderApplies(client, server);

		if (first)
		{
			_serverOrderFirst = serverOrder;
		}

		SshNegotiationResult negotiated = SshNegotiator.Negotiate(client, server, _options.Registry, _strict, serverOrder);
		SshNegotiatedAlgorithms algorithms = negotiated.Algorithms;

		if (!first && ChangesRefusedCipher(algorithms))
		{
			throw SshNegotiator.NoMatch(SshAlgorithmCategory.Cipher, "The profile does not allow a later key exchange to change a cipher.");
		}

		// A guess of the peer that is not right is the packet that follows, and it is dropped unread.
		_discardGuessed = (IsServer ? client : server).FirstKexPacketFollows && !negotiated.IsGuessRight;

		ISshKeyExchangeAlgorithm method = Find(_options.Registry.KeyExchanges, algorithms.KeyExchange);
		// "null" names no algorithm: there is no key to verify, and the method has to prove the server by itself.
		ISshPublicKeyAlgorithm? hostKey = algorithms.HostKey == SshNegotiator.NULL_HOST_KEY
			? null
			: Find(_options.Registry.PublicKeyAlgorithms, algorithms.HostKey);
		SshExchangeContext context = CreateContext(method, algorithms.HostKey);
		context.ClientInit = clientInit;
		context.ServerInit = serverInit;

		if (first)
		{
			NoteExtensionIndicator(client, server);
		}

		SshKeyExchangeResult result = await RunAgreedMethodAsync(method, context, negotiated.IsGuessRight).ConfigureAwait(false);
		bool kept = false;

		bool trusted = false;

		try
		{
			if (!IsServer)
			{
				trusted = await AuthenticateServerAsync(method, hostKey, result, reExchange: !first).ConfigureAwait(false);

				// RFC 4253 section 10: after the first exchange only, as that is the one a service request follows.
				if (first)
				{
					_awaitingServerProof = method.ServerProof == SshServerProof.Implicit;
				}
			}

			if (first)
			{
				SessionId = result.ExchangeHash.ToArray();
				KeyExchangeState = result.KeyExchangeState;
				kept = true;
			}

			byte[]? extensionInfo = first ? BuildExtensionInfo(algorithms) : null;
			await ChangeKeysAsync(algorithms, method, result, extensionInfo).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(result.SharedSecret.Span);

			if (!kept)
			{
				result.KeyExchangeState?.Dispose();
			}
		}

		Algorithms = algorithms;
		Protection = Protected(algorithms) | (trusted ? SshTransportProtections.ServerAuthentication : SshTransportProtections.None);
		_strictFirstExchange = false;

		// RFC 8308 section 2.4: the peer's extension information can only be the packet right after this.
		_extensionSlot = first;
		LogKeys(algorithms);
		CompleteExchange();
	}

	private bool ChangesRefusedCipher(SshNegotiatedAlgorithms next) =>
		_options.Registry.Restriction is { AllowsCipherChange: false }
		&& (next.CipherClientToServer != Algorithms!.CipherClientToServer || next.CipherServerToClient != Algorithms.CipherServerToClient);

	private SshExchangeContext CreateContext(ISshKeyExchangeAlgorithm method, string hostKeyAlgorithm)
	{
		ISshSigner? signer = hostKeyAlgorithm == SshNegotiator.NULL_HOST_KEY
			? null
			: (_options as SshServerTransportOptions)?.HostKeys.First(candidate => ((SshServerTransportOptions)_options).Signs(candidate, hostKeyAlgorithm));

		return new SshExchangeContext(this, method)
		{
			HostKeyAlgorithm = hostKeyAlgorithm,
			Random = _random,
			HostName = (_options as SshClientTransportOptions)?.HostName ?? string.Empty,
			Signer = signer,
			HostKeyBlob = signer?.PublicKey.Blob ?? default,
			ClientIdentification = IsServer ? _peerLine : _ownLine,
			ServerIdentification = IsServer ? _ownLine : _peerLine,
		};
	}

	/// <summary>Builds what this side offers.</summary>
	private SshKeyExchangeInit Offer()
	{
		ISshRegistry registry = _options.Registry;
		SshKeyExchangeInit all = SshKeyExchangeInit.Create(registry, _random);

		// The markers count only in the first KEXINIT.
		IReadOnlyList<string> markers = SessionId.IsEmpty && OffersStrictKeyExchange ? SshStrictKeyExchange.Markers(IsServer) : [];

		IReadOnlyList<string> indicators = SessionId.IsEmpty && _options.ExtensionNegotiation ? [SshExtensionInfo.Indicator(IsServer)] : [];

		return all with
		{
			ServerHostKeyAlgorithms = HostKeyOffer(all.ServerHostKeyAlgorithms),
			KeyExchangeAlgorithms = [.. all.KeyExchangeAlgorithms, .. PreferenceIndicator(), .. indicators, .. markers],
		};
	}

	// RFC 4462 section 5: a client lists "null" last and only while a method can run with it; a server lists it only when
	// it has no host key, and then alone.
	private List<string> HostKeyOffer(IReadOnlyList<string> registered)
	{
		SshServerTransportOptions? server = _options as SshServerTransportOptions;
		List<string> offer =
		[
			.. registered.Where(name => name != SshNegotiator.NULL_HOST_KEY
				&& (server is null || server.HostKeys.Any(signer => server.Signs(signer, name)))),
		];

		// Gap AUT-G22.
		if (server is not { HostKeys.Count: > 0 } && _options.Registry.KeyExchanges.Any(SshNegotiator.RunsWithoutHostKey))
		{
			offer.Add(SshNegotiator.NULL_HOST_KEY);
		}

		return offer;
	}

	private static T Find<T>(ISshRegistryList<T> list, string name)
		where T : class =>
		list.TryGet(name, out T? item)
			? item
			: throw new SshException($"The registry no longer holds {name}.") { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };

	private async ValueTask<SshKeyExchangeResult> RunMethodAsync(ISshKeyExchangeAlgorithm method, SshExchangeContext context)
	{
		try
		{
			return IsServer
				? await method.RunServerAsync(context, _lifetime.Token).ConfigureAwait(false)
				: await method.RunClientAsync(context, _lifetime.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (!_lifetime.IsCancellationRequested && exception is not SshException { DisconnectReason: not null })
		{
			// A method or a signer is a plug-in: whatever it throws without a reason is a failed exchange.
			// Gap TRN-G40.
			throw new SshDisconnectedException("The key exchange method failed.", exception)
			{
				DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
				Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
			};
		}
	}

	private static SshException ExchangeFailed(string message, Exception? cause = null) =>
		new(message, cause) { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };

	/// <summary>Checks the server's signature over the exchange hash and asks whether its key is trusted.</summary>
	/// <returns>
	/// <see langword="true"/>: the verifier accepted the host key, or there is none and the method verifies the server
	/// itself. Everything else throws.
	/// </returns>
	private async ValueTask<bool> AuthenticateServerAsync(
		ISshKeyExchangeAlgorithm method,
		ISshPublicKeyAlgorithm? algorithm,
		SshKeyExchangeResult result,
		bool reExchange)
	{
		SshClientTransportOptions options = (SshClientTransportOptions)_options;
		SshServerProof proof = method.ServerProof;

		// A method is a plug-in: a proof that is not one of the three would be checked by nobody.
		if (proof is not (SshServerProof.HostSignature or SshServerProof.Method or SshServerProof.Implicit))
		{
			throw ExchangeFailed("The key exchange method declares no known proof of the server.");
		}

		bool signed = proof == SshServerProof.HostSignature;

		if (algorithm is null)
		{
			// With "null" the server can send no host key, and only the method proves who it is.
			return proof == SshServerProof.Method && result.HostKeyBlob.IsEmpty
				? true
				: throw ExchangeFailed("A key exchange without a host key got one, or does not prove the server.");
		}

		if (result.HostKeyBlob.IsEmpty)
		{
			// Only a method that declares that it verifies the server itself does without a host key: a signature needs
			// one, and the use of the new keys proves only that the peer ran the exchange, not who it is.
			return proof == SshServerProof.Method ? true : throw ExchangeFailed("The server sent no host key.");
		}

		SshPublicKey key = new() { KeyType = algorithm.KeyType, Blob = result.HostKeyBlob.ToArray() };
		bool named;

		try
		{
			named = new SshDataReader(key.Blob.Span).ReadName() == algorithm.KeyType;
		}
		catch (SshException exception)
		{
			throw ExchangeFailed("The host key cannot be read.", exception);
		}

		if (!named)
		{
			throw ExchangeFailed("The host key is not of the negotiated type.");
		}

		// Gaps TRN-G31, TRN-G38.
		if (signed && !Verified(algorithm, key, result))
		{
			throw ExchangeFailed("The signature of the server is not valid.");
		}

		SshHostKeyVerification verification;

		try
		{
			SshHostKeyContext context = new()
			{
				HostName = options.HostName,
				Port = options.Port,
				HostKey = key,
				Algorithm = algorithm.Name,
				RemoteEndPoint = _carrier.RemoteEndPoint,
				IsReExchange = reExchange,
				ServerProvedByKeyExchange = proof == SshServerProof.Method,
			};
			verification = await options.HostKeyVerifier.VerifyAsync(context, _lifetime.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !_lifetime.IsCancellationRequested)
		{
			// A verifier that fails refuses the key, also one that gives up by itself.
			throw new SshException("The host key could not be verified.", exception) { DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable };
		}

		if (verification.Decision != SshHostKeyDecision.Trusted)
		{
			throw new SshException("The host key is not trusted.") { DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable };
		}

		// RFC 4253 section 9 lets the host key change in a later exchange. A key of a type already shown is pinned: another
		// one is refused whatever the verifier says. A key of another type goes to the verifier alone, which is told by
		// IsReExchange that the connection is already open.
		if (!_serverKeys.TryGetValue(key.KeyType, out byte[]? shown))
		{
			_serverKeys.Add(key.KeyType, key.Blob.ToArray());
		}
		else if (!shown.AsSpan().SequenceEqual(key.Blob.Span))
		{
			throw new SshException("The server presented another host key than before on this connection.")
			{
				DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
			};
		}

		return true;
	}

	private static bool Verified(ISshPublicKeyAlgorithm algorithm, SshPublicKey key, SshKeyExchangeResult result)
	{
		if (result.HostKeySignature.IsEmpty)
		{
			return false;
		}

		try
		{
			return algorithm.Verify(key, result.ExchangeHash.Span, result.HostKeySignature.Span);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException or ArgumentException)
		{
			return false;
		}
	}

	/// <summary>Sends and receives NEWKEYS and puts the new keys of each direction into use right after it.</summary>
	private async ValueTask ChangeKeysAsync(
		SshNegotiatedAlgorithms algorithms,
		ISshKeyExchangeAlgorithm method,
		SshKeyExchangeResult result,
		byte[]? extensionInfo)
	{
		byte[] secret = SshExchangeKeys.EncodeSecret(result.SharedSecret.Span, method.SharedSecretEncoding);

		try
		{
			using SshExchangeKeys.Material outgoing = Derive(algorithms, clientToServer: !IsServer, method.Hash, secret, result.ExchangeHash.Span);
			using SshExchangeKeys.Material incoming = Derive(algorithms, clientToServer: IsServer, method.Hash, secret, result.ExchangeHash.Span);

			string sending = IsServer ? algorithms.CompressionServerToClient : algorithms.CompressionClientToServer;
			PostNewKeys(outgoing, sending, extensionInfo);

			if ((await ReadExchangeMessageAsync().ConfigureAwait(false)).Payload.Span is not [SshMessageNumbers.NEWKEYS])
			{
				throw Violation("NEWKEYS was expected.");
			}

			_reader.Protect(incoming.Cipher, incoming.CreateDecryptor(), incoming.Mac, incoming.CreateMac());
			_receivedUsage = new SshKeyUsage(_options.Limits, incoming.Cipher.BlockSize);
			ChangeDecompression(IsServer ? algorithms.CompressionClientToServer : algorithms.CompressionServerToClient);
			_reader.RefuseSequenceWrap = false;

			if (_strict)
			{
				_reader.RestartSequence();
			}
		}
		finally
		{
			CryptographicOperations.ZeroMemory(secret);
		}
	}

	private SshExchangeKeys.Material Derive(
		SshNegotiatedAlgorithms algorithms,
		bool clientToServer,
		ISshHash hash,
		ReadOnlySpan<byte> secret,
		ReadOnlySpan<byte> exchangeHash)
	{
		ISshCipherAlgorithm cipher = Find(_options.Registry.Ciphers, clientToServer ? algorithms.CipherClientToServer : algorithms.CipherServerToClient);
		ISshMacAlgorithm? mac = cipher.MacMode == SshCipherMacMode.Separate
			? Find(_options.Registry.Macs, (clientToServer ? algorithms.MacClientToServer : algorithms.MacServerToClient)!)
			: null;

		return new SshExchangeKeys.Material(cipher, mac, clientToServer, hash, secret, exchangeHash, SessionId.Span);
	}

	// NEWKEYS, then the new keys for what follows it, as one write.
	private void PostNewKeys(SshExchangeKeys.Material outgoing, string compression, byte[]? extensionInfo)
	{
		// Made now: the key material is cleared before the write runs.
		ISshCipherAlgorithm cipher = outgoing.Cipher;
		ISshMacAlgorithm? macAlgorithm = outgoing.Mac;
		ISshPacketEncryptor encryptor = outgoing.CreateEncryptor();
		ISshMac? mac = outgoing.CreateMac();

		void Discard()
		{
			encryptor.Dispose();
			mac?.Dispose();
		}

		Post(
			async cancellationToken =>
			{
				bool taken = false;

				try
				{
					await WriteAsync(SshTransportMessages.NewKeys(), cancellationToken).ConfigureAwait(false);
					_writer.Protect(cipher, encryptor, macAlgorithm, mac);
					taken = true;
				}
				finally
				{
					if (!taken)
					{
						Discard();
					}
				}

				_sentUsage = new SshKeyUsage(_options.Limits, cipher.BlockSize);
				_exposesNextIv = cipher.ExposesNextIv;
				ChangeCompression(compression);
				_writer.RefuseSequenceWrap = false;

				if (_strict)
				{
					_writer.RestartSequence();
				}

				// The client's must be its next packet, so it goes before anything that waited for the new keys.
				// Gap TRN-G26.
				if (extensionInfo is not null)
				{
					await WriteAsync(extensionInfo, cancellationToken).ConfigureAwait(false);
				}

				_held = false;
				ResumeSending();
			},
			Discard);
	}

	/// <summary>Says what the negotiated algorithms protect in both directions.</summary>
	private SshTransportProtections Protected(SshNegotiatedAlgorithms algorithms)
	{
		const string NONE = "none";
		SshTransportProtections protections = SshTransportProtections.None;

		if (algorithms.CipherClientToServer != NONE && algorithms.CipherServerToClient != NONE)
		{
			protections |= SshTransportProtections.Confidentiality;
		}

		if (Authenticates(algorithms.CipherClientToServer, algorithms.MacClientToServer)
			&& Authenticates(algorithms.CipherServerToClient, algorithms.MacServerToClient))
		{
			protections |= SshTransportProtections.Integrity;
		}

		return protections;

		bool Authenticates(string cipherName, string? macName)
		{
			ISshCipherAlgorithm cipher = Find(_options.Registry.Ciphers, cipherName);

			return cipher.MacMode == SshCipherMacMode.Separate
				? macName != NONE && Find(_options.Registry.Macs, macName!).TagLength > 0
				: cipher.TagLength > 0;
		}
	}
}
