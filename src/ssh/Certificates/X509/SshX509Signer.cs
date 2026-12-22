// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Signs with the private key of a certificate and presents the certificate chain as the public key. A server uses it
/// as a host key, a client to authenticate.
/// </summary>
/// <remarks>
/// <para>
/// The private key stays in the signer that is wrapped, which may be a key in memory, in an agent or in a token. The
/// wrapped signer produces the signature of the matching plain algorithm; for
/// <see cref="SshX509AlgorithmNames.X509V3_RSA2048_SHA256"/> the <c>rsa-sha2-256</c> signature is renamed
/// <c>rsa2048-sha256</c>. A self-signed root at the end of the configured chain may be left out of the blob;
/// intermediates never are.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 3.
/// </para>
/// </remarks>
public sealed class SshX509Signer : ISshSigner
{
	/// <summary>Initializes a new instance of the <see cref="SshX509Signer"/> class.</summary>
	/// <param name="algorithm">The algorithm and format name, one of <see cref="SshX509AlgorithmNames"/>.</param>
	/// <param name="certificates">The certificate of the key first, then the certificates that certify it.</param>
	/// <param name="signer">The signer that holds the private key of the first certificate.</param>
	/// <param name="ocspResponses">DER encoded OCSP responses to send with the chain.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when the chain does not form, or the key of the first certificate is not the signer's or does not fit the
	/// algorithm, for example an RSA key under 2048 bits for <c>x509v3-rsa2048-sha256</c>.
	/// </exception>
	public SshX509Signer(string algorithm, IReadOnlyList<X509Certificate2> certificates, ISshSigner signer, IReadOnlyList<ReadOnlyMemory<byte>>? ocspResponses = null) =>
		throw new NotImplementedException();

	/// <inheritdoc />
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public SshPublicKey PublicKey => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; } = [];

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
