// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The key type <c>ssh-rsa</c>. The signature algorithms that use its keys sign with SHA-2.</summary>
/// <remarks>
/// <para>
/// Keys of 2048 to 16384 bits are accepted, unless the type is made with another lower bound; the size is read from the
/// blob before any RSA operation.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6 for the key type. The accepted size range is a GoldBull design choice.
/// </para>
/// </remarks>
public sealed class SshRsaKeyType : ISshKeyType, ISshKeyGenerator
{
	// rsaEncryption (RFC 8017 appendix C).
	private const string RSA_ENCRYPTION = "1.2.840.113549.1.1.1";
	private const int DEFAULT_BITS = 3072;
	// Gap ALG-G5.
	private const int MINIMUM_BITS = 2048;
	private const int MAXIMUM_BITS = 16384;
	private const int LOWEST_BITS = 1024;

	private readonly int _minimumBits;

	/// <summary>Initializes a new instance of the <see cref="SshRsaKeyType"/> class, for keys of 2048 bits and more.</summary>
	public SshRsaKeyType()
		: this(MINIMUM_BITS)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshRsaKeyType"/> class that accepts smaller keys.</summary>
	/// <param name="minimumBits">The smallest modulus taken from a peer or a file, 1024 to 2048 bits.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="minimumBits"/> is outside that range.</exception>
	/// <remarks>
	/// <para>
	/// A bound under 2048 bits is for peers that have nothing better; the legacy package uses it. Keys are still
	/// generated with 2048 bits or more.
	/// </para>
	/// <para>
	/// Specification: RFC 9142 sections 1.2.3 and 3.
	/// </para>
	/// </remarks>
	public SshRsaKeyType(int minimumBits)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(minimumBits, LOWEST_BITS);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumBits, MINIMUM_BITS);
		_minimumBits = minimumBits;
	}

	/// <inheritdoc />
	public string Name => SshKeyEncoding.RSA_KEY_TYPE;

	/// <inheritdoc />
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => SshKeyEncoding.TryReadRsa(blob, out _, _minimumBits);

	/// <inheritdoc />
	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	/// <inheritdoc />
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		if (SshPkcs8.Read(privateKeyInfo, out _, out ReadOnlySpan<byte> privateKey) != RSA_ENCRYPTION)
		{
			return null;
		}

		// The size is judged before the platform does any arithmetic with it.
		if (ModulusBits(privateKey) > MAXIMUM_BITS)
		{
			throw new SshKeyException("The RSA key is too large.") { Failure = SshKeyFailure.Unsupported };
		}

		RSA rsa = RSA.Create();

		try
		{
			rsa.ImportPkcs8PrivateKey(privateKeyInfo, out _);

			return Accepted(rsa);
		}
		catch (CryptographicException exception)
		{
			rsa.Dispose();

			throw new SshKeyException("The RSA private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// The agent form lacks <c>d mod (p-1)</c> and <c>d mod (q-1)</c>, so they are computed with
	/// <see cref="System.Numerics.BigInteger"/>. Its copies of the private exponent and the primes cannot be erased and stay
	/// in memory until it is reused.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		RSAParameters parameters = SshAgentKeyForm.ReadRsa(data, out bytesRead);
		RSA rsa = RSA.Create();

		try
		{
			rsa.ImportParameters(parameters);

			return Accepted(rsa);
		}
		catch (CryptographicException exception)
		{
			rsa.Dispose();

			throw new SshKeyException("The RSA private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
		finally
		{
			CryptographicOperations.ZeroMemory(parameters.D);
			CryptographicOperations.ZeroMemory(parameters.P);
			CryptographicOperations.ZeroMemory(parameters.Q);
			CryptographicOperations.ZeroMemory(parameters.DP);
			CryptographicOperations.ZeroMemory(parameters.DQ);
			CryptographicOperations.ZeroMemory(parameters.InverseQ);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// <para>
	/// The default is 3072 bits. A size is a multiple of 8 from 2048 to 16384.
	/// </para>
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns and disposes it.")]
	public ISshPrivateKey Generate(int? size = null)
	{
		int bits = size ?? DEFAULT_BITS;

		if (bits is < MINIMUM_BITS or > MAXIMUM_BITS || bits % 8 != 0)
		{
			throw new ArgumentOutOfRangeException(nameof(size), bits, "An RSA key has a multiple of 8 bits from 2048 to 16384.");
		}

		return new SshRsaPrivateKey(RSA.Create(bits));
	}

	// A key this type would not accept from a peer is not taken as a private key either.
	private SshRsaPrivateKey Accepted(RSA rsa)
	{
		SshRsaPrivateKey key = new(rsa);

		if (IsValidPublicKey(key.PublicKey.Blob.Span))
		{
			// The callers turn a failure into a damaged key and dispose of the RSA object.
			SshKeyPairCheck.Demand(rsa);

			return key;
		}

		key.Dispose();

		throw new SshKeyException("The RSA key has a size or an exponent that is not used.") { Failure = SshKeyFailure.Unsupported };
	}

	// The modulus is the second number of an RSAPrivateKey (RFC 8017 appendix A.1.2).
	private static long ModulusBits(ReadOnlySpan<byte> privateKey)
	{
		try
		{
			ReadOnlySpan<byte> fields = SshPkcs8.Next(ref privateKey);
			SshPkcs8.Integer(ref fields);

			return SshPkcs8.Integer(ref fields).GetBitLength();
		}
		catch (AsnContentException exception)
		{
			throw new SshKeyException("The RSA private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshRsaKeyType other && other._minimumBits == _minimumBits;

	/// <inheritdoc />
	public override int GetHashCode() => _minimumBits;
}
