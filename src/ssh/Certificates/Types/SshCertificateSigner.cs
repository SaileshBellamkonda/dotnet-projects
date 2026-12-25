// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Presents a certificate and signs with the key it certifies, as a user key or as a host key.
/// </summary>
/// <remarks>
/// <para>
/// The signature follows the rules of the plain key type, so the key may be held anywhere: in memory, in an agent or in a
/// token.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1.5.1 and 3.2.
/// </para>
/// </remarks>
public sealed class SshCertificateSigner : ISshSigner
{
	private readonly SshCertificate _certificate;
	private readonly ISshSigner _key;

	/// <summary>Creates the signer of a certificate.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="key">The signer of the certified key, which the caller owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the certificate does not certify the key.</exception>
	public SshCertificateSigner(SshCertificate certificate, ISshSigner key)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		ArgumentNullException.ThrowIfNull(key);

		if (!certificate.SubjectKey.Blob.Span.SequenceEqual(key.PublicKey.Blob.Span))
		{
			throw new ArgumentException("The certificate does not certify the key.", nameof(key));
		}

		_certificate = certificate;
		_key = key;
		Algorithms =
		[
			.. SshCertificateFormat.SignatureAlgorithms(certificate.Format.PlainType)
				.Where(key.Algorithms.Contains)
				.Select(name => name + certificate.Format.Suffix),
		];
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey => _certificate.PublicKey;

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms { get; }

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">Thrown when the key does not sign with the algorithm.</exception>
	// Gap EXP-G44.
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(algorithm);

		if (!Algorithms.Contains(algorithm, StringComparer.Ordinal))
		{
			throw new SshKeyException($"The key cannot sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		return _key.SignAsync(algorithm[..^_certificate.Format.Suffix.Length], data, cancellationToken);
	}
}
