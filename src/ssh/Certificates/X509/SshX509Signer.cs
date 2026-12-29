// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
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
	private readonly SshX509Format _format;
	private readonly ISshSigner _signer;

	/// <summary>Initializes a new instance of the <see cref="SshX509Signer"/> class.</summary>
	/// <param name="algorithm">The algorithm and format name, one of <see cref="SshX509AlgorithmNames"/>.</param>
	/// <param name="certificates">The certificate of the key first, then the certificates that certify it.</param>
	/// <param name="signer">The signer that holds the private key of the first certificate.</param>
	/// <param name="ocspResponses">DER encoded OCSP responses to send with the chain.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when the chain does not form, or the key of the first certificate is not the signer's or does not fit the
	/// algorithm, for example an RSA key under 2048 bits for <c>x509v3-rsa2048-sha256</c>.
	/// </exception>
	public SshX509Signer(string algorithm, IReadOnlyList<X509Certificate2> certificates, ISshSigner signer, IReadOnlyList<ReadOnlyMemory<byte>>? ocspResponses = null)
	{
		ArgumentNullException.ThrowIfNull(algorithm);
		ArgumentNullException.ThrowIfNull(certificates);
		ArgumentNullException.ThrowIfNull(signer);

		if (!SshX509Format.TryGet(algorithm, out SshX509Format? format)
			|| certificates.Count == 0
			|| !format.Fits(certificates[0])
			|| !format.IsLongEnough(certificates[0])
			|| !SshX509Blob.IsChain(certificates))
		{
			throw new ArgumentException("The certificates do not form a chain for the algorithm.", nameof(certificates));
		}

		if (!signer.Algorithms.Contains(format.PlainAlgorithm) || !signer.PublicKey.Blob.Span.SequenceEqual(format.PlainKey(certificates[0])))
		{
			throw new ArgumentException($"The signer does not sign '{format.PlainAlgorithm}' with the key of the certificate.", nameof(signer));
		}

		// A self-signed certificate at the end is the root, which the peer has to hold itself.
		X509Certificate2 last = certificates[^1];
		bool root = certificates.Count > 1 && last.IssuerName.RawData.AsSpan().SequenceEqual(last.SubjectName.RawData);
		X509Certificate2[] sent = [.. certificates.Take(certificates.Count - (root ? 1 : 0))];

		if (ocspResponses?.Count > sent.Length)
		{
			throw new ArgumentException("There are more OCSP responses than certificates.", nameof(ocspResponses));
		}

		_format = format;
		_signer = signer;
		PublicKey = new SshPublicKey { KeyType = algorithm, Blob = SshX509Blob.Write(algorithm, sent, ocspResponses ?? []) };
		Algorithms = [algorithm];
	}

	/// <inheritdoc />
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; }

	/// <inheritdoc />
	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (algorithm != _format.Name)
		{
			throw new SshKeyException($"This key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		ReadOnlyMemory<byte> signature = await _signer.SignAsync(_format.PlainAlgorithm, data, cancellationToken).ConfigureAwait(false);

		return _format.SignatureName == _format.PlainAlgorithm ? signature : Renamed(signature.Span);
	}

	// x509v3-rsa2048-sha256 is the signature of rsa-sha2-256 under another name (RFC 6187 section 3.3).
	private byte[] Renamed(ReadOnlySpan<byte> signature)
	{
		SshDataReader reader = new(signature);

		if (reader.ReadName() != _format.PlainAlgorithm)
		{
			throw new SshKeyException("The wrapped signer answered with another algorithm.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(_format.SignatureName);
		writer.WriteString(reader.ReadString());

		return output.WrittenSpan.ToArray();
	}
}
