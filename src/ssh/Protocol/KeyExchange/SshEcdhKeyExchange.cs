// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The elliptic curve Diffie-Hellman methods on the NIST curves.</summary>
/// <remarks>
/// <para>
/// The client sends <c>SSH_MSG_KEX_ECDH_INIT</c> with its point and the server answers with its host key, its point and
/// its signature over the exchange hash. The shared secret is encoded as an mpint.
/// </para>
/// <para>
/// Specification: RFC 5656 sections 4, 6 and 10.1.
/// </para>
/// </remarks>
public sealed class SshEcdhKeyExchange : ISshKeyExchangeAlgorithm
{
	private SshEcdhKeyExchange()
	{
	}

	/// <summary>Gets <c>ecdh-sha2-nistp256</c>.</summary>
	/// <value>The method with SHA-256.</value>
	public static SshEcdhKeyExchange NistP256 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdh-sha2-nistp384</c>.</summary>
	/// <value>The method with SHA-384.</value>
	public static SshEcdhKeyExchange NistP384 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdh-sha2-nistp521</c>.</summary>
	/// <value>The method with SHA-512.</value>
	public static SshEcdhKeyExchange NistP521 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshHash Hash => throw new NotImplementedException();

	/// <inheritdoc />
	public SshSharedSecretEncoding SharedSecretEncoding => throw new NotImplementedException();

	/// <inheritdoc />
	public SshServerProof ServerProof => throw new NotImplementedException();

	/// <inheritdoc />
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => throw new NotImplementedException();

	/// <inheritdoc />
	public int SecurityStrength => throw new NotImplementedException();

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
