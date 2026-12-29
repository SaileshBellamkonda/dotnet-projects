// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>The key type <c>ssh-dss</c>.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 9987 section 5.2.</remarks>
[SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "ssh-dss is DSA (RFC 4253 section 6.6); only a consumer that adds the legacy algorithms gets it.")]
internal sealed class SshDsaKeyType : ISshKeyType
{
	// id-dsa (RFC 3279 section 2.3.2).
	private const string DSA_OID = "1.2.840.10040.4.1";

	public string Name => SshLegacyAlgorithmNames.SSH_DSS;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => SshDsaEncoding.TryRead(blob, out _);

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		if (!IsDsa(privateKeyInfo))
		{
			return null;
		}

		DSA dsa = DSA.Create();

		try
		{
			dsa.ImportPkcs8PrivateKey(privateKeyInfo, out _);

			return Accepted(dsa);
		}
		catch (CryptographicException exception)
		{
			dsa.Dispose();

			throw Damaged(exception);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		DSAParameters parameters = default;

		try
		{
			SshDataReader reader = new(data);
			ReadOnlySpan<byte> p = SshDsaEncoding.Positive(ref reader);
			ReadOnlySpan<byte> q = SshDsaEncoding.Positive(ref reader);
			ReadOnlySpan<byte> g = SshDsaEncoding.Positive(ref reader);
			ReadOnlySpan<byte> y = SshDsaEncoding.Positive(ref reader);
			ReadOnlySpan<byte> x = SshDsaEncoding.Positive(ref reader);
			bytesRead = data.Length - reader.Remaining;

			if (!SshDsaEncoding.IsUsable(p, q, g, y) || x.Length > q.Length)
			{
				throw Unused();
			}

			parameters = SshDsaEncoding.Public(p, q, g, y);
			parameters.X = SshDsaEncoding.Padded(x, q.Length);
			DSA dsa = DSA.Create();

			try
			{
				dsa.ImportParameters(parameters);

				return Accepted(dsa);
			}
			catch (CryptographicException)
			{
				dsa.Dispose();

				throw;
			}
		}
		catch (Exception exception) when (exception is CryptographicException or (SshException and not SshKeyException))
		{
			throw Damaged(exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(parameters.X);
		}
	}

	private static SshKeyException Damaged(Exception cause) => new("The DSA private key is damaged.", cause) { Failure = SshKeyFailure.Malformed };

	private static SshKeyException Unused() => new("The DSA key has sizes that are not used.") { Failure = SshKeyFailure.Unsupported };

	// Says whether the structure is one of a DSA key, and refuses a prime that is too long before .NET works with it.
	private static bool IsDsa(ReadOnlySpan<byte> privateKeyInfo)
	{
		try
		{
			ReadOnlySpan<byte> info = Content(privateKeyInfo, out _);
			_ = AsnDecoder.ReadIntegerBytes(info, AsnEncodingRules.BER, out int version);
			ReadOnlySpan<byte> algorithm = Content(info[version..], out _);

			if (AsnDecoder.ReadObjectIdentifier(algorithm, AsnEncodingRules.BER, out int identifier) != DSA_OID)
			{
				return false;
			}

			ReadOnlySpan<byte> domain = Content(algorithm[identifier..], out _);
			ReadOnlySpan<byte> prime = AsnDecoder.ReadIntegerBytes(domain, AsnEncodingRules.BER, out _);

			return prime.Length <= SshDsaEncoding.MAXIMUM_PRIME_LENGTH + 1 ? true : throw Unused();
		}
		catch (AsnContentException exception)
		{
			throw Damaged(exception);
		}
	}

	private static ReadOnlySpan<byte> Content(ReadOnlySpan<byte> sequence, out int consumed)
	{
		AsnDecoder.ReadSequence(sequence, AsnEncodingRules.BER, out int offset, out int length, out consumed);

		return sequence.Slice(offset, length);
	}

	// A key this type would not accept from a peer is not taken as a private key either.
	private static SshDsaPrivateKey Accepted(DSA dsa)
	{
		SshPublicKey publicKey = SshDsaEncoding.PublicKey(dsa.ExportParameters(includePrivateParameters: false));

		if (!SshDsaEncoding.TryRead(publicKey.Blob.Span, out _))
		{
			throw Refuse(dsa);
		}

		DemandPair(dsa);

		return new SshDsaPrivateKey(dsa, publicKey);
	}

	// Not every platform checks that the private value belongs to the public one, so a signature is made and checked.
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-dss signs with SHA-1, where a consumer turns it on.")]
	private static void DemandPair(DSA dsa)
	{
		byte[] message = "key pair check"u8.ToArray();
		byte[] signature = dsa.SignData(message, HashAlgorithmName.SHA1);
		using DSA publicKey = DSA.Create(dsa.ExportParameters(includePrivateParameters: false));

		if (!publicKey.VerifyData(message, signature, HashAlgorithmName.SHA1))
		{
			dsa.Dispose();

			throw new CryptographicException("The private value does not belong to the public key.");
		}
	}

	private static SshKeyException Refuse(DSA dsa)
	{
		dsa.Dispose();

		return Unused();
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshDsaKeyType;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshDsaKeyType).GetHashCode(StringComparison.Ordinal);
}
