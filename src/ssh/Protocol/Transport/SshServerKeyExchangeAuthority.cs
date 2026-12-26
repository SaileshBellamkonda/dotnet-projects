// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The authority of a server's key exchange in the server's own process: it holds the host keys, builds the KEXINIT,
/// runs the method and signs the hash.
/// </summary>
/// <remarks>
/// <para>
/// A transport that is given no <see cref="SshServerTransportOptions.KeyExchangeAuthority"/> makes one of these from its
/// options. One instance serves one connection.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7, 7.1, 7.2 and 8; draft-ietf-sshm-strict-kex-03 section 3.
/// </para>
/// </remarks>
public sealed class SshServerKeyExchangeAuthority : ISshServerKeyExchangeAuthority
{
	private readonly SshServerTransportOptions _options;
	private readonly ISshRandom _random;
	private byte[]? _kexInit;

	// Fixed by the first exchange for the whole connection.
	private bool _strict;
	private int _running;

	/// <summary>Initializes a new instance of the <see cref="SshServerKeyExchangeAuthority"/> class.</summary>
	/// <param name="options">
	/// The registry, the host keys, the random source, the limits and what the KEXINIT offers. Its own authority is not
	/// used.
	/// </param>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	public SshServerKeyExchangeAuthority(SshServerTransportOptions options)
		: this(options, validated: false)
	{
	}

	// The transport has validated its options already, and a source of transient keys is asked once for that.
	internal SshServerKeyExchangeAuthority(SshServerTransportOptions options, bool validated)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (!validated)
		{
			options.Validate();
		}

		_options = options;
		_random = options.Random ?? new SshSystemRandom();
	}

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId { get; private set; }

	/// <summary>Gets what this instance negotiated in the latest exchange it completed.</summary>
	/// <value><see langword="null"/> before the first one has completed.</value>
	public SshNegotiatedAlgorithms? Algorithms { get; private set; }

	/// <summary>Gets what <see cref="Algorithms"/> protect in both directions.</summary>
	/// <value>Never server authentication, which only a client establishes.</value>
	public SshTransportProtections Protection =>
		Algorithms is { } agreed ? SshNegotiatedProtection.Of(_options.Registry, agreed) : SshTransportProtections.None;

	/// <inheritdoc />
	public ReadOnlyMemory<byte> CreateKexInit()
	{
		_kexInit = SshKexInitOffer.Create(_options, _random, first: SessionId.IsEmpty).ToPayload();

		return _kexInit;
	}

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunAsync(
		SshServerKeyExchangeRequest request,
		ISshKeyExchangeChannel channel,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(channel);

		if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
		{
			throw new InvalidOperationException("Another exchange is running.");
		}

		try
		{
			return await ExchangeAsync(request, channel, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Volatile.Write(ref _running, 0);
		}
	}

	private async ValueTask<SshKeyExchangeResult> ExchangeAsync(
		SshServerKeyExchangeRequest request,
		ISshKeyExchangeChannel channel,
		CancellationToken cancellationToken)
	{
		// Taken, so that no KEXINIT of this side serves two exchanges.
		byte[] serverInit = Interlocked.Exchange(ref _kexInit, null)
			?? throw new InvalidOperationException("No KEXINIT of this side waits for an exchange.");
		SshKeyExchangeInit client = SshKeyExchangeInit.Parse(request.ClientInit.Span);
		SshKeyExchangeInit server = SshKeyExchangeInit.Parse(serverInit);
		bool first = SessionId.IsEmpty;

		if (first)
		{
			_strict = SshStrictKeyExchange.IsAgreed(client, server);
		}

		SshNegotiatedAlgorithms algorithms = SshNegotiator
			.Negotiate(client, server, _options.Registry, _strict, SshKexInitOffer.ServerOrderApplies(_options, client, server))
			.Algorithms;
		ISshKeyExchangeAlgorithm method = SshTransport.Find(_options.Registry.KeyExchanges, algorithms.KeyExchange);
		ISshSigner? signer = algorithms.HostKey == SshNegotiator.NULL_HOST_KEY
			? null
			: _options.HostKeys.First(candidate => _options.Signs(candidate, algorithms.HostKey));
		SshExchangeContext context = new(channel, isServer: true, method)
		{
			HostKeyAlgorithm = algorithms.HostKey,
			Random = _random,
			Signer = signer,
			HostKeyBlob = signer?.PublicKey.Blob ?? default,
			ClientIdentification = request.ClientIdentification,
			ServerIdentification = request.ServerIdentification,
			ClientInit = request.ClientInit,
			ServerInit = serverInit,
		};
		SshKeyExchangeResult result = await method.RunServerAsync(context, cancellationToken).ConfigureAwait(false);

		if (first)
		{
			SessionId = result.ExchangeHash.ToArray();
		}

		Algorithms = algorithms;

		return result;
	}
}
