// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>The RSA key sizes of the profile.</summary>
/// <remarks>Specification: RFC 9212 section 7.</remarks>
internal static class SshCnsaRsaKeys
{
	/// <summary>Says whether a public key blob that was read as an RSA key has a modulus of 3072 or 4096 bits.</summary>
	public static bool HasProfileSize(ReadOnlySpan<byte> blob)
	{
		SshDataReader reader = new(blob);
		_ = reader.ReadString();
		_ = reader.ReadString();

		return new BigInteger(reader.ReadString(), isUnsigned: false, isBigEndian: true).GetBitLength() is 3072 or 4096;
	}
}

/// <summary><c>rsa-sha2-512</c> with keys of the profile's sizes only.</summary>
/// <remarks>Specification: RFC 9212 sections 5 and 7.</remarks>
internal sealed class SshCnsaRsaAlgorithm(ISshPublicKeyAlgorithm inner) : ISshPublicKeyAlgorithm
{
	public string Name => inner.Name;

	public string KeyType => inner.KeyType;

	public SshHostKeyCapabilities Capabilities => inner.Capabilities;

	// The size is looked at after the signature, which shows that the blob is an RSA key.
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return inner.Verify(publicKey, data, signature) && SshCnsaRsaKeys.HasProfileSize(publicKey.Blob.Span);
	}
}

/// <summary>The <c>ssh-rsa</c> key type with keys of the profile's sizes only.</summary>
/// <remarks>Specification: RFC 9212 section 7.</remarks>
internal sealed class SshCnsaRsaKeyType(ISshKeyType inner) : ISshKeyType
{
	public string Name => inner.Name;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => inner.IsValidPublicKey(blob) && SshCnsaRsaKeys.HasProfileSize(blob);

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => inner.GetFingerprintInput(publicKey);

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) =>
		inner.ImportPkcs8PrivateKey(privateKeyInfo) is ISshPrivateKey key ? Allowed(key) : null;

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) =>
		Allowed(inner.ImportAgentPrivateKey(data, out bytesRead));

	// A key this type would not accept from a peer is not taken as a private key either.
	private ISshPrivateKey Allowed(ISshPrivateKey key)
	{
		if (IsValidPublicKey(key.PublicKey.Blob.Span))
		{
			return key;
		}

		key.Dispose();

		throw new SshKeyException("The profile allows RSA keys of 3072 or 4096 bits only.") { Failure = SshKeyFailure.Unsupported };
	}
}
