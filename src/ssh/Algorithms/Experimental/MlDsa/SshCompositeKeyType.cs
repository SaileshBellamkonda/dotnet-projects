// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The key type <c>ssh-mldsa87-p384</c>.</summary>
/// <remarks>Specification: draft-ietf-sshm-composite-sigs-01 sections 4.1.2 and 4.1.4.</remarks>
internal sealed class SshCompositeKeyType : ISshKeyType
{
	public string Name => SshComposite.NAME;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob)
	{
		if (!SshComposite.TryReadPublicKey(blob, out _, out ECParameters ecdsaKey))
		{
			return false;
		}

		try
		{
			using ECDsa ecdsa = ECDsa.Create(ecdsaKey);

			return true;
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) =>
		SshPrivateKeyInfo.Algorithm(privateKeyInfo) == SshCompositePrivateKeyInfo.OBJECT_IDENTIFIER
			? SshCompositePrivateKeyInfo.Read(privateKeyInfo)
			: null;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		byte[] scalar = [];
		ECDsa? ecdsa = null;

		try
		{
			SshDataReader reader = new(data);
			ReadOnlySpan<byte> publicValue = reader.ReadString();
			ReadOnlySpan<byte> secret = reader.ReadString();
			bytesRead = data.Length - reader.Remaining;
			int seedLength = MLDsaAlgorithm.MLDsa87.PrivateSeedSizeInBytes;

			if (secret.Length <= seedLength)
			{
				throw SshPostQuantumEncoding.Damaged("The agent form holds no composite private key.");
			}

			SshDataReader rest = new(secret[seedLength..]);
			BigInteger d = rest.ReadMpint();

			if (rest.Remaining != 0 || d.Sign <= 0 || d.GetByteCount(isUnsigned: true) > SshComposite.FIELD_LENGTH
				|| !SshComposite.TryReadPublicKey(SshPostQuantumEncoding.Blob(SshComposite.NAME, publicValue), out ReadOnlySpan<byte> mlDsaKey, out ECParameters parameters))
			{
				throw SshPostQuantumEncoding.Damaged("The agent form holds no composite private key.");
			}

			scalar = new byte[SshComposite.FIELD_LENGTH];
			_ = d.TryWriteBytes(scalar.AsSpan(scalar.Length - d.GetByteCount(isUnsigned: true)), out _, isUnsigned: true, isBigEndian: true);
			parameters.D = scalar;

			ecdsa = ECDsa.Create(parameters);
			SshComposite.DemandPair(ecdsa, parameters);
			SshCompositePrivateKey key = SshCompositePrivateKey.Import(secret[..seedLength], ecdsa);
			ecdsa = null;

			if (!key.MlDsaPublicKey.AsSpan().SequenceEqual(mlDsaKey))
			{
				key.Dispose();

				throw SshPostQuantumEncoding.Damaged("The ML-DSA seed does not belong to the public key.");
			}

			return key;
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or (SshException and not SshKeyException))
		{
			throw SshPostQuantumEncoding.Damaged("The agent form of the key is damaged.", exception);
		}
		finally
		{
			ecdsa?.Dispose();
			CryptographicOperations.ZeroMemory(scalar);
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCompositeKeyType;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshCompositeKeyType).GetHashCode(StringComparison.Ordinal);
}
