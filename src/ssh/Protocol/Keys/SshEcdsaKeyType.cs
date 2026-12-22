// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The ECDSA key types on the NIST curves.</summary>
/// <remarks>Specification: RFC 5656 sections 3.1, 6.2 and 10.1.</remarks>
public sealed class SshEcdsaKeyType : ISshKeyType, ISshKeyGenerator
{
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
			// The import refuses a point that is not on the curve.
			using ECDsa ecdsa = ECDsa.Create(parameters);

			return true;
		}
		catch (CryptographicException)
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
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPrivateKey Generate(int? size = null) => throw new NotImplementedException();
}
