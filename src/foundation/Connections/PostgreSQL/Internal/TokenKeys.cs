// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL.Internal;

/// <summary>The encryption keys of one operation, and the form of a kept token: AES-256-GCM, bound to its row.</summary>
/// <remarks>
/// A payload is a format byte, a random nonce, the ciphertext and the tag. The namespace and the key of the row are the associated
/// data, so a payload moved to another row does not decrypt. Disposing clears the keys.
/// </remarks>
internal sealed class TokenKeys : IDisposable
{
	private const int KEY_LENGTH = 32;
	private const int NONCE_LENGTH = 12;
	private const int TAG_LENGTH = 16;
	private const byte FORMAT = 1;

	private readonly byte[] _current;
	private readonly byte[]? _previous;

	private TokenKeys(byte[] current, byte[]? previous)
	{
		_current = current;
		_previous = previous;
	}

	/// <summary>Reads the keys that the references name.</summary>
	/// <param name="secrets">Reads the references.</param>
	/// <param name="current">The reference of the key to write with.</param>
	/// <param name="previous">The reference of a key that is accepted for reading, or nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe.</param>
	/// <returns>The keys.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a setting is not a secret reference or does not hold 32 bytes as base64.</exception>
	/// <exception cref="ConnectionException">Thrown when a reference does not resolve.</exception>
	public static async ValueTask<TokenKeys> ReadAsync(IConnectionSecrets secrets, string current, string? previous, CancellationToken cancellationToken)
	{
		byte[] key = await ReadKeyAsync(secrets, nameof(PostgreSqlOAuth2TokenStoreOptions.EncryptionKey), current, cancellationToken).ConfigureAwait(false);
		byte[]? older = string.IsNullOrWhiteSpace(previous)
			? null
			: await ReadKeyAsync(secrets, nameof(PostgreSqlOAuth2TokenStoreOptions.PreviousEncryptionKey), previous, cancellationToken).ConfigureAwait(false);
		return new TokenKeys(key, older);
	}

	/// <summary>Encrypts a state with the current key.</summary>
	/// <param name="state">The state.</param>
	/// <param name="row">The associated data of the row.</param>
	/// <returns>The payload.</returns>
	public byte[] Encrypt(OAuth2TokenState state, byte[] row)
	{
		byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(state, TokenStateJsonContext.Default.OAuth2TokenState);
		try
		{
			byte[] payload = new byte[1 + NONCE_LENGTH + plaintext.Length + TAG_LENGTH];
			payload[0] = FORMAT;
			Span<byte> nonce = payload.AsSpan(1, NONCE_LENGTH);
			RandomNumberGenerator.Fill(nonce);

			using AesGcm cipher = new(_current, TAG_LENGTH);
			cipher.Encrypt(nonce, plaintext, payload.AsSpan(1 + NONCE_LENGTH, plaintext.Length), payload.AsSpan(payload.Length - TAG_LENGTH), row);
			return payload;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(plaintext);
		}
	}

	/// <summary>Decrypts a payload with the current key, or else the previous one.</summary>
	/// <param name="payload">The payload.</param>
	/// <param name="row">The associated data of the row.</param>
	/// <returns>The state.</returns>
	/// <exception cref="InvalidOperationException">Thrown when neither key decrypts the payload.</exception>
	public OAuth2TokenState Decrypt(byte[] payload, byte[] row)
	{
		if (payload.Length > 1 + NONCE_LENGTH + TAG_LENGTH && payload[0] == FORMAT)
		{
			byte[] plaintext = new byte[payload.Length - 1 - NONCE_LENGTH - TAG_LENGTH];
			try
			{
				if (TryDecrypt(_current, payload, plaintext, row) || (_previous is not null && TryDecrypt(_previous, payload, plaintext, row)))
				{
					return JsonSerializer.Deserialize(plaintext, TokenStateJsonContext.Default.OAuth2TokenState)
						?? throw new InvalidOperationException("A kept token holds nothing.");
				}
			}
			finally
			{
				CryptographicOperations.ZeroMemory(plaintext);
			}
		}

		throw new InvalidOperationException(
			"A kept token does not decrypt with the encryption keys of the token store. Set PreviousEncryptionKey to the key it was written with, or delete its row and authorise again.");
	}

	/// <inheritdoc />
	public void Dispose()
	{
		CryptographicOperations.ZeroMemory(_current);
		CryptographicOperations.ZeroMemory(_previous);
	}

	private static bool TryDecrypt(byte[] key, byte[] payload, byte[] plaintext, byte[] row)
	{
		using AesGcm cipher = new(key, TAG_LENGTH);
		try
		{
			cipher.Decrypt(
				payload.AsSpan(1, NONCE_LENGTH), payload.AsSpan(1 + NONCE_LENGTH, plaintext.Length), payload.AsSpan(payload.Length - TAG_LENGTH), plaintext, row);
			return true;
		}
		catch (AuthenticationTagMismatchException)
		{
			return false;
		}
	}

	private static async ValueTask<byte[]> ReadKeyAsync(IConnectionSecrets secrets, string setting, string reference, CancellationToken cancellationToken)
	{
		// A key written into the settings would end up wherever the configuration does
		if (!reference.StartsWith("secret:", StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"{setting} of the token store is a secret reference, written as secret:{{scheme}}:{{reference}}.");
		}

		ConnectionDefinition settings = new()
		{
			Name = "token-store",
			Type = "token-store",
			Settings = new Dictionary<string, string> { [setting] = reference },
		};
		string value = await secrets.ReadAsync(settings, setting, cancellationToken).ConfigureAwait(false) ?? string.Empty;

		byte[] key = new byte[KEY_LENGTH + 1];
		try
		{
			return Convert.TryFromBase64String(value, key, out int length) && length == KEY_LENGTH
				? key[..KEY_LENGTH]
				: throw new InvalidOperationException($"{setting} of the token store is not {KEY_LENGTH} bytes written as base64.");
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}
	}
}
