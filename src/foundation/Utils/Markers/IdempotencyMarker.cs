// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Utils.Markers;

/// <summary>Derives a short marker from an idempotency key, to find an item that an earlier attempt created.</summary>
/// <remarks>
/// <para>
/// The marker is <c>gb-idem-</c> followed by the first 32 hexadecimal characters of the SHA-256 of the key in UTF-8. It
/// holds lowercase ASCII letters, digits and single hyphens in 40 characters, so it can be stored in an HTML comment, as a
/// tag or as a label.
/// </para>
/// <para>
/// The value of a key never changes between releases, because an item that was marked earlier has to be found again. A
/// marker is no secret and proves nothing: anyone who knows or guesses the key can compute it.
/// </para>
/// </remarks>
public static class IdempotencyMarker
{
	private const string PREFIX = "gb-idem-";
	private const int HASH_BYTES_KEPT = 16;

	// Throws on half a surrogate pair instead of writing U+FFFD, which would give different keys one marker.
	private static readonly UTF8Encoding s_encoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Gets the marker of a key.</summary>
	/// <param name="key">The idempotency key. Keys are compared character by character, without normalization.</param>
	/// <returns>The marker.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is empty or white space, or is not well-formed UTF-16.</exception>
	public static string For(string key)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
		SHA256.HashData(s_encoding.GetBytes(key), hash);
		return PREFIX + Convert.ToHexStringLower(hash[..HASH_BYTES_KEPT]);
	}
}
