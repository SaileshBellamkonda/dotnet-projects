// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>The exchange hash of one key exchange and the keys of one direction.</summary>
/// <remarks>Specification: RFC 4253 sections 7.2 and 8; RFC 8731 section 3.1.</remarks>
internal static class SshExchangeKeys
{
	/// <summary>Encodes a shared secret as it goes into the hashes. The caller zeroes the result.</summary>
	public static byte[] EncodeSecret(ReadOnlySpan<byte> secret, SshSharedSecretEncoding encoding)
	{
		int sign = 0;

		if (encoding == SshSharedSecretEncoding.Mpint)
		{
			// The raw secret is an unsigned big-endian integer; an mpint drops leading zeros and keeps the sign bit clear.
			int first = secret.IndexOfAnyExcept((byte)0);
			secret = first < 0 ? [] : secret[first..];
			sign = !secret.IsEmpty && (secret[0] & 0x80) != 0 ? 1 : 0;
		}

		byte[] encoded = new byte[sizeof(uint) + sign + secret.Length];
		BinaryPrimitives.WriteUInt32BigEndian(encoded, (uint)(sign + secret.Length));
		secret.CopyTo(encoded.AsSpan(sizeof(uint) + sign));

		return encoded;
	}

	/// <summary>
	/// Hashes the two identifications, the two key exchange init payloads, the fields of the method and the secret.
	/// </summary>
	public static void ComputeHash(
		ISshHash hash,
		ReadOnlySpan<byte> clientIdentification,
		ReadOnlySpan<byte> serverIdentification,
		ReadOnlySpan<byte> clientInit,
		ReadOnlySpan<byte> serverInit,
		ReadOnlySpan<byte> methodFields,
		ReadOnlySpan<byte> encodedSecret,
		Span<byte> destination)
	{
		using ISshIncrementalHash digest = hash.CreateIncremental();
		AppendString(digest, clientIdentification);
		AppendString(digest, serverIdentification);
		AppendString(digest, clientInit);
		AppendString(digest, serverInit);
		digest.Append(methodFields);
		digest.Append(encodedSecret);
		digest.GetHashAndReset(destination);
	}

	private static void AppendString(ISshIncrementalHash digest, ReadOnlySpan<byte> value)
	{
		Span<byte> length = stackalloc byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(length, (uint)value.Length);
		digest.Append(length);
		digest.Append(value);
	}

	/// <summary>The initialization vector and the keys of one direction, zeroed on disposal.</summary>
	public sealed class Material : IDisposable
	{
		private readonly byte[] _iv;
		private readonly byte[] _key;
		private readonly byte[] _macKey;

		public Material(
			ISshCipherAlgorithm cipher,
			ISshMacAlgorithm? mac,
			bool clientToServer,
			ISshHash hash,
			ReadOnlySpan<byte> encodedSecret,
			ReadOnlySpan<byte> exchangeHash,
			ReadOnlySpan<byte> sessionId)
		{
			Cipher = cipher;
			Mac = mac;
			SshKeyDerivation derivation = new();
			_iv = new byte[cipher.IvLength];
			_key = new byte[cipher.KeyLength];
			_macKey = new byte[mac?.KeyLength ?? 0];

			derivation.DeriveKey(hash, encodedSecret, exchangeHash, clientToServer ? SshKeyPurpose.IvClientToServer : SshKeyPurpose.IvServerToClient, sessionId, _iv);
			derivation.DeriveKey(hash, encodedSecret, exchangeHash, clientToServer ? SshKeyPurpose.EncryptionKeyClientToServer : SshKeyPurpose.EncryptionKeyServerToClient, sessionId, _key);
			derivation.DeriveKey(hash, encodedSecret, exchangeHash, clientToServer ? SshKeyPurpose.IntegrityKeyClientToServer : SshKeyPurpose.IntegrityKeyServerToClient, sessionId, _macKey);
		}

		public ISshCipherAlgorithm Cipher { get; }

		public ISshMacAlgorithm? Mac { get; }

		public ISshPacketEncryptor CreateEncryptor() => Cipher.CreateEncryptor(_key, _iv);

		public ISshPacketDecryptor CreateDecryptor() => Cipher.CreateDecryptor(_key, _iv);

		public ISshMac? CreateMac() => Mac?.Create(_macKey);

		public void Dispose()
		{
			CryptographicOperations.ZeroMemory(_iv);
			CryptographicOperations.ZeroMemory(_key);
			CryptographicOperations.ZeroMemory(_macKey);
		}
	}
}
