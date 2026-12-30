// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The ECDSA signature algorithms on the NIST curves.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 5656 section 3.1.
/// </para>
/// <para>
/// Verification accepts redundant leading zero bytes on <c>r</c> and <c>s</c>, which RFC 4251 section 5 forbids a
/// writer to send, because a peer that pads them would be rejected although its signature is correct. No other mpint
/// is read this way.
/// </para>
/// </remarks>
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
			ReadOnlySpan<byte> r = values.ReadString();
			ReadOnlySpan<byte> s = values.ReadString();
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

	// A positive mpint at the fixed width .NET takes. Gap TRN-G27: redundant leading zero bytes are skipped here.
	private static bool TryWrite(ReadOnlySpan<byte> mpint, Span<byte> destination)
	{
		// A set top bit is a negative number.
		if (mpint.IsEmpty || (mpint[0] & 0x80) != 0)
		{
			return false;
		}

		ReadOnlySpan<byte> value = mpint.TrimStart((byte)0);

		if (value.IsEmpty || value.Length > destination.Length)
		{
			return false;
		}

		destination.Clear();
		value.CopyTo(destination[^value.Length..]);

		return true;
	}
}
