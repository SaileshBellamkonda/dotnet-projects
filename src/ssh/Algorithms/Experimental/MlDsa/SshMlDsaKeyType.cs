// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The key types <c>ssh-mldsa-44</c>, <c>-65</c> and <c>-87</c>.</summary>
/// <remarks>
/// <para>
/// The draft leaves private keys open. An agent is given the public key and then the 32 byte seed.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 sections 4 and 5; RFC 9881 section 6.
/// </para>
/// </remarks>
internal sealed class SshMlDsaKeyType(SshMlDsaParameterSet set) : ISshKeyType
{
	public string Name => set.Name;

	// Every string of the right length is an encoded ML-DSA key.
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) =>
		SshPostQuantumEncoding.TryRead(blob, set.Name, out ReadOnlySpan<byte> key) && key.Length == set.Algorithm.PublicKeySizeInBytes;

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns and disposes it.")]
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		if (SshPrivateKeyInfo.Algorithm(privateKeyInfo) != set.ObjectIdentifier)
		{
			return null;
		}

		try
		{
			return new SshMlDsaPrivateKey(MLDsa.ImportPkcs8PrivateKey(privateKeyInfo));
		}
		catch (CryptographicException exception)
		{
			throw SshPostQuantumEncoding.Damaged("The ML-DSA private key is damaged.", exception);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		MLDsa? mlDsa = null;

		try
		{
			SshDataReader reader = new(data);
			ReadOnlySpan<byte> publicValue = reader.ReadString();
			ReadOnlySpan<byte> seed = reader.ReadString();
			bytesRead = data.Length - reader.Remaining;

			if (seed.Length != set.Algorithm.PrivateSeedSizeInBytes)
			{
				throw SshPostQuantumEncoding.Damaged("The agent form holds no ML-DSA seed.");
			}

			mlDsa = MLDsa.ImportMLDsaPrivateSeed(set.Algorithm, seed);

			// The public key that came with it has to be the one the seed makes.
			if (!publicValue.SequenceEqual(mlDsa.ExportMLDsaPublicKey()))
			{
				throw SshPostQuantumEncoding.Damaged("The ML-DSA seed does not belong to the public key.");
			}

			SshMlDsaPrivateKey key = new(mlDsa);
			mlDsa = null;

			return key;
		}
		catch (Exception exception) when (exception is CryptographicException or (SshException and not SshKeyException))
		{
			throw SshPostQuantumEncoding.Damaged("The agent form of the key is damaged.", exception);
		}
		finally
		{
			mlDsa?.Dispose();
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshMlDsaKeyType other && other.Name == Name;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
