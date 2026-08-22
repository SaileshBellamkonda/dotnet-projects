// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Computes what the database keeps of an API key: <c>HMAC-SHA3-256(pepper, UTF-8(hub name) || 0x00 || ASCII(raw key))</c>.
/// </summary>
/// <remarks>
/// <para>
/// The hub name is part of the input, so that a stored value moved to another hub no longer verifies. The input of two
/// different pairs of hub and key is never the same, because the key always takes its last 60 bytes.
/// </para>
/// <para>
/// This is a persisted format: a change to it invalidates every issued key.
/// </para>
/// </remarks>
internal static class ApiKeyMac
{
	/// <summary>The length of a MAC in bytes.</summary>
	internal const int MAC_LENGTH = 32;

	/// <summary>The most code points a stored hub name has: the table's check allows no more.</summary>
	private const int MAX_HUB_NAME_LENGTH = 255;

	/// <summary>The most UTF-8 bytes a stored hub name has, at four bytes for each code point.</summary>
	internal const int MAX_HUB_NAME_BYTES = MAX_HUB_NAME_LENGTH * 4;

	private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Computes the MAC of a key for a hub.</summary>
	/// <param name="pepper">The pepper, the HMAC's key.</param>
	/// <param name="hubName">The hub the key authorizes.</param>
	/// <param name="rawKey">The raw key.</param>
	/// <param name="destination">Receives the <see cref="MAC_LENGTH"/> bytes of the MAC.</param>
	/// <returns>
	/// <see langword="false"/>, writing nothing, for what no stored row can have: a hub name that is not valid UTF-16 or has
	/// more than 255 code points, or a key that is not <see cref="ApiKeyFormat.LENGTH"/> ASCII characters.
	/// </returns>
	internal static bool TryCompute(ReadOnlySpan<byte> pepper, string hubName, string rawKey, Span<byte> destination)
	{
		if (rawKey.Length != ApiKeyFormat.LENGTH || !Ascii.IsValid(rawKey))
		{
			return false;
		}

		int hubBytes;
		try
		{
			hubBytes = StrictUtf8.GetByteCount(hubName);
		}
		catch (EncoderFallbackException)
		{
			return false;
		}

		// The byte bound first, so that a huge name is not walked; it also keeps the input below in its buffer.
		if (hubBytes > MAX_HUB_NAME_BYTES || CountCodePoints(hubName) > MAX_HUB_NAME_LENGTH)
		{
			return false;
		}

		Span<byte> input = stackalloc byte[MAX_HUB_NAME_BYTES + 1 + ApiKeyFormat.LENGTH];
		_ = StrictUtf8.GetBytes(hubName, input);
		input[hubBytes] = 0;
		int keyBytes = Encoding.ASCII.GetBytes(rawKey, input[(hubBytes + 1)..]);
		_ = HMACSHA3_256.HashData(pepper, input[..(hubBytes + 1 + keyBytes)], destination);
		CryptographicOperations.ZeroMemory(input);
		return true;
	}

	private static int CountCodePoints(string text)
	{
		int count = 0;
		foreach (Rune _ in text.EnumerateRunes())
		{
			count++;
		}

		return count;
	}
}
