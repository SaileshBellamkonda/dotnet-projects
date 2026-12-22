// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Derives the IVs and the keys of a connection from the outcome of a key exchange.</summary>
/// <remarks>Specification: RFC 4253 section 7.2.</remarks>
public sealed class SshKeyDerivation : ISshKeyDerivation
{
	/// <inheritdoc />
	public void DeriveKey(
		ISshHash hash,
		ReadOnlySpan<byte> encodedSharedSecret,
		ReadOnlySpan<byte> exchangeHash,
		SshKeyPurpose purpose,
		ReadOnlySpan<byte> sessionId,
		Span<byte> destination)
	{
		ArgumentNullException.ThrowIfNull(hash);
		int length = hash.HashLength;
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length, nameof(hash));
		using ISshIncrementalHash digest = hash.CreateIncremental();
		int produced = 0;

		// K1 = HASH(K || H || X || session_id); each further block hashes K, H and the output so far.
		while (produced < destination.Length)
		{
			digest.Append(encodedSharedSecret);
			digest.Append(exchangeHash);

			if (produced == 0)
			{
				digest.Append([(byte)purpose]);
				digest.Append(sessionId);
			}
			else
			{
				digest.Append(destination[..produced]);
			}

			Span<byte> rest = destination[produced..];

			if (rest.Length >= length)
			{
				digest.GetHashAndReset(rest[..length]);
				produced += length;
			}
			else
			{
				byte[] block = new byte[length];
				digest.GetHashAndReset(block);
				block.AsSpan(0, rest.Length).CopyTo(rest);
				CryptographicOperations.ZeroMemory(block);
				produced = destination.Length;
			}
		}
	}
}
