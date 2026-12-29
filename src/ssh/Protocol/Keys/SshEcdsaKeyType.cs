// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The ECDSA key types on the NIST curves.</summary>
/// <remarks>Specification: RFC 5656 sections 3.1, 6.2 and 10.1.</remarks>
public sealed class SshEcdsaKeyType : ISshKeyType, ISshKeyGenerator
{
	// id-ecPublicKey (RFC 5480 section 2.1.1).
	private const string EC_PUBLIC_KEY = "1.2.840.10045.2.1";

	private readonly SshNistCurve _curve;

	private SshEcdsaKeyType(SshNistCurve curve) => _curve = curve;

	/// <summary>Gets <c>ecdsa-sha2-nistp256</c>.</summary>
	/// <value>Keys on nistp256.</value>
	public static SshEcdsaKeyType NistP256 { get; } = new(SshNistCurve.P256);

	/// <summary>Gets <c>ecdsa-sha2-nistp384</c>.</summary>
	/// <value>Keys on nistp384.</value>
	public static SshEcdsaKeyType NistP384 { get; } = new(SshNistCurve.P384);

	/// <summary>Gets <c>ecdsa-sha2-nistp521</c>.</summary>
	/// <value>Keys on nistp521.</value>
	public static SshEcdsaKeyType NistP521 { get; } = new(SshNistCurve.P521);

	/// <inheritdoc />
	public string Name => _curve.AlgorithmName;

	/// <inheritdoc />
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob)
	{
		if (!SshKeyEncoding.TryReadEcdsa(blob, _curve, out ECParameters parameters))
		{
			return false;
		}

		try
		{
			using ECDsa ecdsa = ECDsa.Create(parameters);

			return true;
		}
		// Windows reports a point it does not take as an unsupported curve.
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	/// <inheritdoc />
	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	/// <inheritdoc />
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		if (SshPkcs8.Read(privateKeyInfo, out ReadOnlySpan<byte> parameters, out _) != EC_PUBLIC_KEY || !IsThisCurve(parameters))
		{
			return null;
		}

		ECDsa ecdsa = ECDsa.Create();

		try
		{
			ecdsa.ImportPkcs8PrivateKey(privateKeyInfo, out _);
			SshKeyPairCheck.Demand(ecdsa, ecdsa.ExportParameters(includePrivateParameters: false), _curve.Hash);

			return new SshEcdsaPrivateKey(ecdsa);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			ecdsa.Dispose();

			throw new SshKeyException("The ECDSA private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
	}

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		ECParameters parameters = SshAgentKeyForm.ReadEcdsa(data, _curve, out bytesRead);
		ECDsa ecdsa = ECDsa.Create();

		try
		{
			ecdsa.ImportParameters(parameters);
			SshKeyPairCheck.Demand(ecdsa, parameters, _curve.Hash);

			return new SshEcdsaPrivateKey(ecdsa);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			ecdsa.Dispose();

			throw new SshKeyException("The ECDSA private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
		finally
		{
			CryptographicOperations.ZeroMemory(parameters.D);
		}
	}

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns and disposes it.")]
	public ISshPrivateKey Generate(int? size = null) => size is null
		? new SshEcdsaPrivateKey(ECDsa.Create(_curve.Curve))
		: throw new ArgumentOutOfRangeException(nameof(size), size, "The curve sets the size of an ECDSA key.");

	// The parameters name the curve (RFC 5480 section 2.1.1); other forms of them are not read.
	private bool IsThisCurve(ReadOnlySpan<byte> parameters)
	{
		try
		{
			return SshPkcs8.ObjectIdentifier(ref parameters) == _curve.Oid;
		}
		catch (AsnContentException)
		{
			return false;
		}
	}
}
