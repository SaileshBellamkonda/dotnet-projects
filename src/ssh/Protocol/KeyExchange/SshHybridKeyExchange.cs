// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>
/// The methods that combine ML-KEM with elliptic curve Diffie-Hellman. They are offered where the platform has ML-KEM.
/// </summary>
/// <remarks>
/// <para>
/// The client sends its ML-KEM encapsulation key and its point in one string; the server answers with the ciphertext and
/// its point. The shared secret is the hash of both secrets and is encoded as a string.
/// </para>
/// <para>
/// Specification: RFC 10042 sections 2.1, 2.3, 2.4 and 2.5.
/// </para>
/// </remarks>
public sealed class SshHybridKeyExchange : ISshKeyExchangeAlgorithm
{
	private SshHybridKeyExchange()
	{
	}

	/// <summary>Gets <c>mlkem768nistp256-sha256</c>.</summary>
	/// <value>ML-KEM-768 with nistp256 and SHA-256.</value>
	public static SshHybridKeyExchange MlKem768NistP256 => throw new NotImplementedException();

	/// <summary>Gets <c>mlkem1024nistp384-sha384</c>.</summary>
	/// <value>ML-KEM-1024 with nistp384 and SHA-384.</value>
	public static SshHybridKeyExchange MlKem1024NistP384 => throw new NotImplementedException();

	/// <summary>Combines the two secrets of an exchange into the shared secret.</summary>
	/// <param name="postQuantumSecret">The ML-KEM secret.</param>
	/// <param name="classicalSecret">The x coordinate of the elliptic curve secret, at the length of the curve.</param>
	/// <returns>The hash of the first followed by the second. The caller erases it.</returns>
	public byte[] CombineSecrets(ReadOnlySpan<byte> postQuantumSecret, ReadOnlySpan<byte> classicalSecret) =>
		throw new NotImplementedException();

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
