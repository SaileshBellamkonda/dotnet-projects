// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Signs checkpoints with an ECDSA P-384 key of the host.</summary>
/// <remarks>Keep the private key outside the database. Keep the public key, also after you rotate the key out.</remarks>
public sealed class EcdsaLogCheckpointSigner : ILogCheckpointSigner
{
	private readonly ECDsa _key;

	private readonly Lock _gate = new();

	/// <summary>Initializes the signer.</summary>
	/// <param name="key">A private P-384 key. The caller owns it and disposes it after the signer is last used.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the key is not a P-384 key or cannot sign.</exception>
	public EcdsaLogCheckpointSigner(ECDsa key)
	{
		ArgumentNullException.ThrowIfNull(key);
		if (key.KeySize != 384)
		{
			throw new ArgumentException("The checkpoint key must be an ECDSA P-384 key.", nameof(key));
		}

		try
		{
			_ = key.SignData([0], HashAlgorithmName.SHA384);
		}
		catch (CryptographicException exception)
		{
			throw new ArgumentException("The checkpoint key cannot sign; a private key is needed.", nameof(key), exception);
		}

		_key = key;
		KeyId = Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));
	}

	/// <inheritdoc/>
	public string KeyId { get; }

	/// <inheritdoc/>
	public ValueTask<byte[]> SignAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// The members of ECDsa are not promised to be safe for calls at once.
		lock (_gate)
		{
			return ValueTask.FromResult(_key.SignData(data.Span, HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
		}
	}
}
