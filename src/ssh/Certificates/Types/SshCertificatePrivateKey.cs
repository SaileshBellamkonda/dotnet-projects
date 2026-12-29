// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A private key together with its certificate, which an agent can be given.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ExportAgentPrivateKey"/> writes the fields that follow the type name in the certificate form: the
/// certificate and then the private fields, <c>mpint d, iqmp, p, q</c> for RSA, <c>mpint d</c> for ECDSA and the
/// composite private key as one string. The key types that
/// <see cref="SshCertificateAlgorithmsBuilderExtensions.AddCertificates"/> adds read it back.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 2.5; draft-ietf-sshm-composite-sigs-01 section 5.2
/// (https://datatracker.ietf.org/doc/draft-ietf-sshm-composite-sigs/).
/// </para>
/// </remarks>
public sealed class SshCertificatePrivateKey : ISshPrivateKey
{
	private readonly ISshPrivateKey _key;
	private readonly SshCertificateSigner _signer;
	private readonly SshCertificate _certificate;

	/// <summary>Creates the pair.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="key">The certified private key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the certificate does not certify the key.</exception>
	public SshCertificatePrivateKey(SshCertificate certificate, ISshPrivateKey key)
	{
		_signer = new SshCertificateSigner(certificate, key);
		_certificate = certificate;
		_key = key;
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey => _signer.PublicKey;

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms => _signer.Algorithms;

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">Thrown when the key does not sign with the algorithm.</exception>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		_signer.SignAsync(algorithm, data, cancellationToken);

	/// <inheritdoc/>
	/// <returns>
	/// The buffer the certified key exports, without the certificate. The caller owns it and zeroes it after use; this
	/// instance keeps no copy.
	/// </returns>
	public Memory<byte> ExportPkcs8PrivateKey() => _key.ExportPkcs8PrivateKey();

	/// <inheritdoc/>
	/// <returns>
	/// A new buffer that holds the certificate and the private fields. The caller owns it and zeroes it after use. This
	/// instance zeroes every other buffer of private fields it uses to make it, the export of the certified key among
	/// them, also when it fails.
	/// </returns>
	public Memory<byte> ExportAgentPrivateKey()
	{
		Memory<byte> plain = _key.ExportAgentPrivateKey();

		try
		{
			SshDataReader reader = new(plain.Span);

			// n and e, the curve and the point, p, q, g and y, or the composite key come before the private fields.
			int publicFields = _certificate.Format.PlainType switch
			{
				SshCertificateFormat.DSA => 4,
				SshCertificateFormat.COMPOSITE => 1,
				_ => 2,
			};

			for (int field = 0; field < publicFields; field++)
			{
				_ = reader.ReadString();
			}

			ReadOnlySpan<byte> fields = plain.Span[^reader.Remaining..];
			ReadOnlySpan<byte> blob = _certificate.PublicKey.Blob.Span;
			byte[] form = new byte[sizeof(uint) + blob.Length + fields.Length];
			BinaryPrimitives.WriteUInt32BigEndian(form, (uint)blob.Length);
			blob.CopyTo(form.AsSpan(sizeof(uint)));
			fields.CopyTo(form.AsSpan(sizeof(uint) + blob.Length));

			return form;
		}
		catch (SshException exception) when (exception is not SshKeyException)
		{
			throw new SshKeyException("The private key exports fields that cannot be read.", exception) { Failure = SshKeyFailure.Unsupported };
		}
		finally
		{
			CryptographicOperations.ZeroMemory(plain.Span);
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _key.Dispose();
}
