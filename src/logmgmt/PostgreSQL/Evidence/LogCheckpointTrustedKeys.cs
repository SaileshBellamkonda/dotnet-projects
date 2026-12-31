// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Evidence;

internal enum LogSignatureState
{
	Valid,
	Invalid,
	UnknownKey,
}

/// <summary>The public keys that a verification trusts.</summary>
internal sealed class LogCheckpointTrustedKeys : IDisposable
{
	private readonly Dictionary<string, ECDsa> _keys = new(StringComparer.Ordinal);

	/// <summary>Reads the keys.</summary>
	/// <param name="publicKeys">ECDSA P-384 public keys in PEM form.</param>
	/// <exception cref="ArgumentException">Thrown when there is no key or one cannot be used.</exception>
	internal LogCheckpointTrustedKeys(IReadOnlyCollection<string> publicKeys)
	{
		ArgumentNullException.ThrowIfNull(publicKeys);
		if (publicKeys.Count == 0)
		{
			throw new ArgumentException("At least one trusted public key is needed.", nameof(publicKeys));
		}

		foreach (string pem in publicKeys)
		{
			Add(pem);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Kept in the dictionary, or disposed here.")]
	private void Add(string pem)
	{
		ECDsa key = ECDsa.Create();
		bool usable = false;
		try
		{
			key.ImportFromPem(pem);
			usable = key.KeySize == 384;
		}
		catch (Exception exception) when (exception is CryptographicException or ArgumentException)
		{
			// Said below, without the text of the key.
		}

		if (!usable)
		{
			key.Dispose();
			Dispose();
			throw new ArgumentException("A trusted key is not an ECDSA P-384 public key in PEM form.", nameof(pem));
		}

		if (!_keys.TryAdd(Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())), key))
		{
			key.Dispose();
		}
	}

	/// <summary>Checks the signature of a checkpoint.</summary>
	/// <param name="checkpoint">The checkpoint.</param>
	/// <returns>Whether it is valid, invalid or signed by a key that is not trusted.</returns>
	internal LogSignatureState Check(LogCheckpoint checkpoint)
	{
		if (!_keys.TryGetValue(checkpoint.KeyId, out ECDsa? key))
		{
			return LogSignatureState.UnknownKey;
		}

		byte[] signature = new byte[96];

		return Convert.TryFromBase64String(checkpoint.Signature, signature, out int length)
			&& key.VerifyData(LogCheckpointCanonical.SignedForm(checkpoint), signature.AsSpan(0, length), HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
				? LogSignatureState.Valid
				: LogSignatureState.Invalid;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ECDsa key in _keys.Values)
		{
			key.Dispose();
		}
	}
}
