// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The ECDSA signature algorithms on the NIST curves.</summary>
/// <remarks>Specification: RFC 5656 section 3.1.</remarks>
public sealed class SshEcdsaAlgorithm : ISshPublicKeyAlgorithm
{
	private readonly SshNistCurve _curve;

	private SshEcdsaAlgorithm(SshNistCurve curve) => _curve = curve;

	/// <summary>Gets <c>ecdsa-sha2-nistp256</c>.</summary>
	/// <value>Signatures over SHA-256.</value>
	public static SshEcdsaAlgorithm NistP256 { get; } = new(SshNistCurve.P256);

	/// <summary>Gets <c>ecdsa-sha2-nistp384</c>.</summary>
	/// <value>Signatures over SHA-384.</value>
	public static SshEcdsaAlgorithm NistP384 { get; } = new(SshNistCurve.P384);

	/// <summary>Gets <c>ecdsa-sha2-nistp521</c>.</summary>
	/// <value>Signatures over SHA-512.</value>
	public static SshEcdsaAlgorithm NistP521 { get; } = new(SshNistCurve.P521);

	/// <inheritdoc />
	public string Name => _curve.AlgorithmName;

	/// <inheritdoc />
	public string KeyType => _curve.AlgorithmName;

	/// <inheritdoc />
	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		if (!SshKeyEncoding.TryReadEcdsa(publicKey.Blob.Span, _curve, out ECParameters parameters))
		{
			return false;
		}

		try
		{
			SshDataReader reader = new(signature);

			if (reader.ReadName() != Name)
			{
				return false;
			}

			SshDataReader values = new(reader.ReadString());
			BigInteger r = values.ReadMpint();
			BigInteger s = values.ReadMpint();
			int length = _curve.FieldLength;
			Span<byte> fixedForm = stackalloc byte[2 * length];

			if (reader.Remaining != 0 || values.Remaining != 0 || !TryWrite(r, fixedForm[..length]) || !TryWrite(s, fixedForm[length..]))
			{
				return false;
			}

			// .NET refuses r and s that are not below the order of the curve.
			using ECDsa ecdsa = ECDsa.Create(parameters);

			return ecdsa.VerifyData(data, fixedForm, _curve.Hash);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	// A positive integer at the fixed width .NET takes.
	private static bool TryWrite(BigInteger value, Span<byte> destination)
	{
		if (value.Sign <= 0)
		{
			return false;
		}

		int count = value.GetByteCount(isUnsigned: true);

		if (count > destination.Length)
		{
			return false;
		}

		destination.Clear();

		return value.TryWriteBytes(destination[^count..], out _, isUnsigned: true, isBigEndian: true);
	}
}
