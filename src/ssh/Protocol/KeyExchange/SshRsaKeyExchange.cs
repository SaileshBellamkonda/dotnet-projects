// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The <c>rsa2048-sha256</c> method. It is not offered unless it is registered.</summary>
/// <remarks>
/// <para>
/// The server sends its host key and a transient RSA key, the client sends the shared secret encrypted with that key,
/// and the server answers with its signature over the exchange hash. A new transient key is made for every exchange, and
/// a transient key that is also a host key is refused.
/// </para>
/// <para>
/// Specification: RFC 4432 sections 3 to 6 and 8.
/// </para>
/// </remarks>
public sealed class SshRsaKeyExchange : ISshKeyExchangeAlgorithm
{
	/// <summary>Gets or initializes where the transient keys come from.</summary>
	/// <value>
	/// Each call returns the PKCS #8 encoding of an RSA private key, which the method erases after use.
	/// <see langword="null"/>, the default, makes a new 2048-bit key for every exchange.
	/// </value>
	public Func<byte[]>? TransientKeySource { get; init; }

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
