// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// An X.509 certificate key: the sender's certificate chain and the OCSP responses sent with it.
/// </summary>
/// <remarks>
/// <para>
/// The first certificate holds the key and fits the format name; each further one certifies the one before it. A blob
/// that breaks this, that carries more OCSP responses than certificates, that exceeds the limits or that has bytes left
/// over is malformed. Reading it proves nothing about trust: the verifiers of this package decide that.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2 and 2.1.
/// </para>
/// </remarks>
public sealed class SshX509PublicKey : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshX509PublicKey"/> class.</summary>
	/// <param name="format">The format name, one of <see cref="SshX509AlgorithmNames"/>.</param>
	/// <param name="certificates">The sender's certificate first, then the certificates that certify it.</param>
	/// <param name="ocspResponses">DER encoded OCSP responses, at most one per certificate, in any order.</param>
	/// <exception cref="ArgumentException">Thrown when the certificates do not form such a chain.</exception>
	public SshX509PublicKey(string format, IReadOnlyList<X509Certificate2> certificates, IReadOnlyList<ReadOnlyMemory<byte>>? ocspResponses = null)
	{
		ArgumentNullException.ThrowIfNull(format);
		ArgumentNullException.ThrowIfNull(certificates);

		if (!SshX509Format.TryGet(format, out SshX509Format? found)
			|| certificates.Count == 0
			|| !found.Fits(certificates[0])
			|| !SshX509Blob.IsChain(certificates)
			|| ocspResponses?.Count > certificates.Count)
		{
			throw new ArgumentException("The certificates and responses do not form a key of this format.", nameof(certificates));
		}

		Format = format;
		Certificates = [.. certificates.Select(static certificate => X509CertificateLoader.LoadCertificate(certificate.RawData))];
		OcspResponses = [.. (ocspResponses ?? []).Select(static response => new ReadOnlyMemory<byte>(response.ToArray()))];
	}

	private SshX509PublicKey(X509Certificate2[] certificates, ReadOnlyMemory<byte>[] ocspResponses, string format)
	{
		Format = format;
		Certificates = certificates;
		OcspResponses = ocspResponses;
	}

	/// <summary>Gets the format name.</summary>
	/// <value>The name the blob starts with.</value>
	public string Format { get; }

	/// <summary>Gets the certificates.</summary>
	/// <value>The sender's certificate first. The bytes are those received.</value>
	public IReadOnlyList<X509Certificate2> Certificates { get; }

	/// <summary>Gets the OCSP responses.</summary>
	/// <value>DER encoded, as received and not yet verified.</value>
	public IReadOnlyList<ReadOnlyMemory<byte>> OcspResponses { get; }

	/// <summary>Reads a public key blob.</summary>
	/// <param name="publicKey">The key.</param>
	/// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The chain and the responses. The caller disposes it.</returns>
	/// <exception cref="SshKeyException">Thrown when the blob is malformed or exceeds a limit.</exception>
	public static SshX509PublicKey Parse(SshPublicKey publicKey, SshX509Limits? limits = null)
	{
		ArgumentNullException.ThrowIfNull(publicKey);
		List<X509Certificate2> certificates = [];
		bool parsed = false;

		try
		{
			(string format, byte[][] encoded, ReadOnlyMemory<byte>[] responses) = SshX509Blob.Read(publicKey.Blob.Span, limits ?? new SshX509Limits());

			if (format != publicKey.KeyType || !SshX509Format.TryGet(format, out SshX509Format? found))
			{
				throw SshX509Blob.Malformed("The blob is not of an X.509 format that the key names.");
			}

			foreach (byte[] bytes in encoded)
			{
				X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(bytes);
				certificates.Add(certificate);

				// The loader also takes PEM and ignores what follows; only the exact DER is a certificate here.
				if (!certificate.RawData.AsSpan().SequenceEqual(bytes))
				{
					throw SshX509Blob.Malformed("A certificate is not DER encoded.");
				}
			}

			if (!found.Fits(certificates[0]) || !SshX509Blob.IsChain(certificates))
			{
				throw SshX509Blob.Malformed("The certificates do not form a chain for the algorithm.");
			}

			SshX509PublicKey key = new([.. certificates], responses, format);
			parsed = true;

			return key;
		}
		catch (SshException exception) when (exception is not SshKeyException)
		{
			throw SshX509Blob.Malformed("The blob ends too early or holds a bad name.", exception);
		}
		catch (CryptographicException exception)
		{
			throw SshX509Blob.Malformed("A certificate cannot be read.", exception);
		}
		finally
		{
			if (!parsed)
			{
				certificates.ForEach(static certificate => certificate.Dispose());
			}
		}
	}

	/// <summary>Writes the public key blob.</summary>
	/// <returns>The key, whose type is <see cref="Format"/>.</returns>
	public SshPublicKey ToPublicKey() => new() { KeyType = Format, Blob = SshX509Blob.Write(Format, Certificates, OcspResponses) };

	/// <summary>Disposes the certificates.</summary>
	public void Dispose()
	{
		foreach (X509Certificate2 certificate in Certificates)
		{
			certificate.Dispose();
		}
	}
}
