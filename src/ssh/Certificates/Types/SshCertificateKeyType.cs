// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>A certificate type as a key type of the registry.</summary>
/// <remarks>
/// <para>
/// A blob is valid when it is a well formed certificate of this type; an RSA key in it, certified or of the authority,
/// has at least 2048 bits, whatever the limits of a verifier say. The fingerprint is that of the certified key, so that
/// a key and its certificate are one credential. The private key of a composite certificate is read by the composite key
/// type, which another package adds.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1 and 2.5.
/// </para>
/// </remarks>
internal sealed class SshCertificateKeyType(SshCertificateFormat format, Func<ISshKeyType?>? certified = null) : ISshKeyType
{
	/// <inheritdoc />
	public string Name => format.Name;

	/// <inheritdoc />
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => Read(blob.ToArray())?.Format == format;

	/// <inheritdoc />
	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return Read(publicKey.Blob) is { } certificate ? certificate.SubjectKey.Blob : publicKey.Blob;
	}

	/// <inheritdoc />
	/// <remarks>PKCS #8 holds no certificate.</remarks>
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => null;

	/// <inheritdoc />
	/// <remarks>The fields are the certificate and then the private fields of the plain key.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		(SshCertificate certificate, int skipped) = ReadCertificate(data);
		ISshKeyType inner = certified is null ? Plain(certificate.Format.PlainType) : certified() ?? throw NoPrivateForm();
		ReadOnlySpan<byte> rest = data[skipped..];
		byte[] prefix = PublicFields(certificate.SubjectKey);
		byte[] plain = new byte[prefix.Length + rest.Length];
		ISshPrivateKey? key = null;

		try
		{
			prefix.CopyTo(plain, 0);
			rest.CopyTo(plain.AsSpan(prefix.Length));
			key = inner.ImportAgentPrivateKey(plain, out int read);
			bytesRead = skipped + read - prefix.Length;
			SshCertificatePrivateKey pair = new(certificate, key);
			key = null;

			return pair;
		}
		catch (ArgumentException exception)
		{
			throw new SshKeyException("The private key does not belong to the certificate.", exception) { Failure = SshKeyFailure.Malformed };
		}
		finally
		{
			key?.Dispose();
			CryptographicOperations.ZeroMemory(plain);
		}
	}

	/// <summary>Reads a certificate for the registry, or gives <see langword="null"/> where it is not well formed.</summary>
	/// <remarks>The verifiers apply their own limits on principals; nothing is allocated for them here.</remarks>
	internal static SshCertificate? Read(ReadOnlyMemory<byte> blob)
	{
		try
		{
			return SshCertificate.Parse(blob, new SshCertificateLimits { MaximumPrincipals = int.MaxValue, MaximumPrincipalLength = int.MaxValue });
		}
		catch (SshKeyException)
		{
			return null;
		}
	}

	private static (SshCertificate Certificate, int Length) ReadCertificate(ReadOnlySpan<byte> data)
	{
		byte[] blob;
		int length;

		try
		{
			SshDataReader reader = new(data);
			blob = reader.ReadString().ToArray();
			length = data.Length - reader.Remaining;
		}
		catch (SshException exception)
		{
			throw new SshKeyException("The agent form of the key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}

		return (SshCertificate.Parse(blob), length);
	}

	// DSA certificates are verified and not signed with: their private keys are not read.
	private static ISshKeyType Plain(string plainType) => plainType switch
	{
		SshCertificateFormat.RSA => new SshRsaKeyType(),
		"ecdsa-sha2-nistp256" => SshEcdsaKeyType.NistP256,
		"ecdsa-sha2-nistp384" => SshEcdsaKeyType.NistP384,
		"ecdsa-sha2-nistp521" => SshEcdsaKeyType.NistP521,
		_ => throw NoPrivateForm(),
	};

	private static SshKeyException NoPrivateForm() =>
		new("The private form of this certificate is not read.") { Failure = SshKeyFailure.Unsupported };

	// The public fields that come before the private ones in the agent form of the plain key: n and e, curve and point, or
	// the composite key.
	private static byte[] PublicFields(SshPublicKey subject)
	{
		SshDataReader reader = new(subject.Blob.Span);
		_ = reader.ReadName();
		ReadOnlySpan<byte> first = reader.ReadString();
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);

		if (subject.KeyType == SshCertificateFormat.COMPOSITE)
		{
			writer.WriteString(first);

			return buffer.WrittenSpan.ToArray();
		}

		ReadOnlySpan<byte> second = reader.ReadString();

		if (subject.KeyType == SshCertificateFormat.RSA)
		{
			ReadOnlySpan<byte> exponent = first;
			first = second;
			second = exponent;
		}

		writer.WriteString(first);
		writer.WriteString(second);

		return buffer.WrittenSpan.ToArray();
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCertificateKeyType other && other.Name == Name;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
