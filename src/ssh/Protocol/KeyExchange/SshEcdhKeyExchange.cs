// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The elliptic curve Diffie-Hellman methods on the NIST curves.</summary>
/// <remarks>
/// <para>
/// The client sends <c>SSH_MSG_KEX_ECDH_INIT</c> with its point and the server answers with its host key, its point and
/// its signature over the exchange hash. The shared secret is encoded as an mpint. Every exchange uses a new key pair,
/// which the platform generates, and a point of the peer that is not a valid uncompressed point of the curve fails the
/// exchange.
/// </para>
/// <para>
/// Specification: RFC 5656 sections 4, 6 and 10.1.
/// </para>
/// </remarks>
public sealed class SshEcdhKeyExchange : ISshKeyExchangeAlgorithm
{
	private readonly ECCurve _curve;

	private SshEcdhKeyExchange(string name, ECCurve curve, SshSha2Hash hash, int securityStrength)
	{
		Name = name;
		_curve = curve;
		Hash = hash;
		SecurityStrength = securityStrength;
	}

	/// <summary>Gets <c>ecdh-sha2-nistp256</c>.</summary>
	/// <value>The method with SHA-256.</value>
	public static SshEcdhKeyExchange NistP256 { get; } =
		new(SshKeyExchangeNames.ECDH_SHA2_NISTP256, ECCurve.NamedCurves.nistP256, SshSha2Hash.Sha256, 128);

	/// <summary>Gets <c>ecdh-sha2-nistp384</c>.</summary>
	/// <value>The method with SHA-384.</value>
	public static SshEcdhKeyExchange NistP384 { get; } =
		new(SshKeyExchangeNames.ECDH_SHA2_NISTP384, ECCurve.NamedCurves.nistP384, SshSha2Hash.Sha384, 192);

	/// <summary>Gets <c>ecdh-sha2-nistp521</c>.</summary>
	/// <value>The method with SHA-512.</value>
	public static SshEcdhKeyExchange NistP521 { get; } =
		new(SshKeyExchangeNames.ECDH_SHA2_NISTP521, ECCurve.NamedCurves.nistP521, SshSha2Hash.Sha512, 256);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public ISshHash Hash { get; }

	/// <inheritdoc />
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc />
	public SshServerProof ServerProof => SshServerProof.HostSignature;

	/// <inheritdoc />
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	public int SecurityStrength { get; }

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages => SshExchangeMessages.InitAndReply;

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using SshEcdhKeyPair pair = new(_curve);

		return await SshExchangeMessages
			.RunClientAsync(context, this, pair.PublicPoint, point => pair.ComputeSharedSecret(point.Span), cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using SshEcdhKeyPair pair = new(_curve);

		return await SshExchangeMessages
			.RunServerAsync(context, this, point => (pair.PublicPoint.ToArray(), pair.ComputeSharedSecret(point.Span)), cancellationToken)
			.ConfigureAwait(false);
	}
}
