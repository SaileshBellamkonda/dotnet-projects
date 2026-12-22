// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// GSS-API key exchange with ECDH on a NIST curve: <c>gss-nistp256-sha256-</c>, <c>gss-nistp384-sha384-</c> or
/// <c>gss-nistp521-sha512-</c>, followed by the suffix of the mechanism.
/// </summary>
/// <remarks>
/// <para>
/// The server is proved by a GSS integrity code over the exchange hash, so a method needs no host key; a server that
/// has one sends it. A client requests mutual authentication and integrity and fails the exchange without either. Every
/// failure is an <see cref="SshException"/> with <see cref="SshDisconnectReason.KeyExchangeFailed"/>, and a status text
/// of the peer is escaped in its message.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 2.1, 2.3 and 5; RFC 8732 sections 4, 5.1 and 5.2.
/// </para>
/// </remarks>
public sealed class SshGssKeyExchange : ISshKeyExchangeAlgorithm
{
	private SshGssKeyExchange()
	{
	}

	/// <inheritdoc/>
	public string Name => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshHash Hash => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshSharedSecretEncoding SharedSecretEncoding => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshServerProof ServerProof => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => throw new NotImplementedException();

	/// <inheritdoc/>
	public int SecurityStrength => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages => throw new NotImplementedException();

	/// <summary>Makes the method on nistp256 with SHA-256.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	public static SshGssKeyExchange NistP256(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		throw new NotImplementedException();

	/// <summary>Makes the method on nistp384 with SHA-384.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	public static SshGssKeyExchange NistP384(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		throw new NotImplementedException();

	/// <summary>Makes the method on nistp521 with SHA-512.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	public static SshGssKeyExchange NistP521(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		throw new NotImplementedException();

	/// <summary>Forms the name of a GSS method: the prefix and the base64 of the MD5 of the mechanism identifier.</summary>
	/// <param name="prefix">The prefix, which ends in <c>-</c>.</param>
	/// <param name="mechanismOid">The DER encoded object identifier of the mechanism.</param>
	/// <returns>The name. MD5 only forms a name here; nothing is protected by it.</returns>
	public static string GetMethodName(string prefix, ReadOnlySpan<byte> mechanismOid) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
