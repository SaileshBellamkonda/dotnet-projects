// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

/// <content>The key exchange, the first one and those after it.</content>
public sealed partial class SshTransport
{
	/// <summary>
	/// Runs one exchange on the reading flow, from the two KEXINIT messages to NEWKEYS in both directions.
	/// </summary>
	/// <param name="peerInit">The payload of the peer's KEXINIT.</param>
	private async ValueTask ExchangeKeysAsync(ReadOnlyMemory<byte> peerInit)
	{
		byte[] ownInit = await SendKexInitAsync().ConfigureAwait(false);
		ReadOnlyMemory<byte> clientInit = IsServer ? peerInit : ownInit;
		ReadOnlyMemory<byte> serverInit = IsServer ? ownInit : peerInit;
		SshNegotiatedAlgorithms algorithms = SshNegotiator
			.Negotiate(SshKeyExchangeInit.Parse(clientInit.Span), SshKeyExchangeInit.Parse(serverInit.Span), _options.Registry)
			.Algorithms;

		ISshKeyExchangeAlgorithm method = Find(_options.Registry.KeyExchanges, algorithms.KeyExchange);
		ISshPublicKeyAlgorithm hostKey = Find(_options.Registry.PublicKeyAlgorithms, algorithms.HostKey);
		ISshSigner? signer = (_options as SshServerTransportOptions)?.HostKeys.First(candidate => candidate.Algorithms.Contains(hostKey.Name));
		SshExchangeContext context = new(this, method)
		{
			HostKeyAlgorithm = hostKey.Name,
			Random = _random,
			HostName = (_options as SshClientTransportOptions)?.HostName ?? string.Empty,
			Signer = signer,
			HostKeyBlob = signer?.PublicKey.Blob ?? default,
			ClientIdentification = IsServer ? _peerLine : _ownLine,
			ServerIdentification = IsServer ? _ownLine : _peerLine,
			ClientInit = clientInit,
			ServerInit = serverInit,
		};

		SshKeyExchangeResult result = await RunMethodAsync(method, context).ConfigureAwait(false);
		bool first = SessionId.IsEmpty;
		bool kept = false;

		bool trusted = false;

		try
		{
			if (!IsServer)
			{
				trusted = await AuthenticateServerAsync(method, hostKey, result, reExchange: !first).ConfigureAwait(false);
			}

			if (first)
			{
				SessionId = result.ExchangeHash.ToArray();
				KeyExchangeState = result.KeyExchangeState;
				kept = true;
			}

			await ChangeKeysAsync(algorithms, method, result).ConfigureAwait(false);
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
		await CompleteExchangeAsync().ConfigureAwait(false);
	}

	/// <summary>Sends this side's KEXINIT, unless the current exchange already has one, and holds back other sends.</summary>
	private async ValueTask<byte[]> SendKexInitAsync()
	{
		await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			if (_ownInit is null)
			{
				byte[] payload = Offer().ToPayload();
				_exchange = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_ownInit = payload;
				await WriteAsync(payload).ConfigureAwait(false);
			}

			return _ownInit;
		}
		finally
		{
			_sending.Release();
		}
	}

	private async ValueTask CompleteExchangeAsync()
	{
		await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			_ownInit = null;
			_exchange?.TrySetResult();
			_exchange = null;
		}
		finally
		{
			_sending.Release();
		}
	}

	/// <summary>Builds what this side offers.</summary>
	private SshKeyExchangeInit Offer()
	{
		ISshRegistry registry = _options.Registry;
		SshKeyExchangeInit all = SshKeyExchangeInit.Create(registry, _random);

		// Not offered until the transport does what they need: strict key exchange and the delayed start.
		IReadOnlyList<string> ciphers = [.. registry.Ciphers.Where(static cipher => !cipher.RequiresStrictKeyExchange).Select(static cipher => cipher.Name)];
		IReadOnlyList<string> compressions = [.. registry.Compressions.Where(static method => !method.StartsAfterAuthentication).Select(static method => method.Name)];

		return all with
		{
			ServerHostKeyAlgorithms = _options is SshServerTransportOptions server
				? [.. all.ServerHostKeyAlgorithms.Where(name => server.HostKeys.Any(signer => signer.Algorithms.Contains(name)))]
				: all.ServerHostKeyAlgorithms,
			EncryptionClientToServer = ciphers,
			EncryptionServerToClient = ciphers,
			CompressionClientToServer = compressions,
			CompressionServerToClient = compressions,
		};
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
	/// <returns><see langword="true"/> when the verifier accepted a host key; a method without one is not asked about.</returns>
	private async ValueTask<bool> AuthenticateServerAsync(
		ISshKeyExchangeAlgorithm method,
		ISshPublicKeyAlgorithm algorithm,
		SshKeyExchangeResult result,
		bool reExchange)
	{
		SshClientTransportOptions options = (SshClientTransportOptions)_options;
		bool signed = method.ServerProof == SshServerProof.HostSignature;

		if (result.HostKeyBlob.IsEmpty)
		{
			if (signed)
			{
				throw ExchangeFailed("The server sent no host key.");
			}

			return false;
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
				ServerProvedByKeyExchange = !signed,
			};
			verification = await options.HostKeyVerifier.VerifyAsync(context, _lifetime.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// A verifier that fails refuses the key.
			throw new SshException("The host key could not be verified.", exception) { DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable };
		}

		if (verification.Decision != SshHostKeyDecision.Trusted)
		{
			throw new SshException("The host key is not trusted.") { DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable };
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
	private async ValueTask ChangeKeysAsync(SshNegotiatedAlgorithms algorithms, ISshKeyExchangeAlgorithm method, SshKeyExchangeResult result)
	{
		byte[] secret = SshExchangeKeys.EncodeSecret(result.SharedSecret.Span, method.SharedSecretEncoding);

		try
		{
			using SshExchangeKeys.Material outgoing = Derive(algorithms, clientToServer: !IsServer, method.Hash, secret, result.ExchangeHash.Span);
			using SshExchangeKeys.Material incoming = Derive(algorithms, clientToServer: IsServer, method.Hash, secret, result.ExchangeHash.Span);

			await SendNewKeysAsync(outgoing, IsServer ? algorithms.CompressionServerToClient : algorithms.CompressionClientToServer).ConfigureAwait(false);

			if ((await ReadExchangeMessageAsync().ConfigureAwait(false)).Payload.Span is not [SshMessageNumbers.NEWKEYS])
			{
				throw Violation("NEWKEYS was expected.");
			}

			_reader.Protect(incoming.Cipher, incoming.CreateDecryptor(), incoming.Mac, incoming.CreateMac());
			_decompressor?.Dispose();
			_decompressor = Find(_options.Registry.Compressions, IsServer ? algorithms.CompressionClientToServer : algorithms.CompressionServerToClient)
				.CreateDecompressor();
			_reader.RefuseSequenceWrap = false;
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

	private async ValueTask SendNewKeysAsync(SshExchangeKeys.Material outgoing, string compression)
	{
		await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			await WriteAsync(SshTransportMessages.NewKeys()).ConfigureAwait(false);
			_writer.Protect(outgoing.Cipher, outgoing.CreateEncryptor(), outgoing.Mac, outgoing.CreateMac());
			_compressor?.Dispose();
			_compressor = Find(_options.Registry.Compressions, compression).CreateCompressor();
			_writer.RefuseSequenceWrap = false;
		}
		finally
		{
			_sending.Release();
		}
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
