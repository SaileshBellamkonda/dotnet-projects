// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Computes the drift-detection hash of a device configuration.
/// </summary>
/// <remarks>
/// <para>
/// The hash is the SHA-256 of the UTF-8 encoding of the <em>normalized, unredacted</em> configuration text (see
/// <see cref="ConfigNormalizer"/>), rendered as <strong>upper-case</strong> hexadecimal by
/// <see cref="Convert.ToHexString(byte[])"/>. Upper-case is the convention the workflow step contracts publish
/// (<c>DeviceConfigSnapshotV2.Sha256</c>), so every consumer that compares hashes as strings agrees. The hash covers
/// secrets; never log the text it was computed from.
/// </para>
/// <para>
/// A plain hash of a configuration that holds secrets is an oracle: anyone who sees the hash can test a guess of a weak secret, or of a whole configuration, offline. <see cref="ComputeKeyed(string, ReadOnlySpan{byte})"/>
/// closes it with HMAC-SHA256 under a key that only the party holding the stored hashes knows. It has the same length and the same upper-case form as <see cref="Compute(string)"/>, so a consumer that compares
/// hashes as strings does not change; only hashes made with the same key are comparable. The key is never copied, logged, or named in an exception.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ConfigHash
{
	/// <summary>The length of the hexadecimal hash string.</summary>
	public const int HEX_LENGTH = 64;

	/// <summary>The shortest key, in bytes, that <see cref="ComputeKeyed(string, ReadOnlySpan{byte})"/> accepts.</summary>
	/// <remarks>A shorter key can be searched for, which would bring the oracle back. Use 32 random bytes.</remarks>
	public const int MINIMUM_KEY_LENGTH = 16;

	private const int STACK_LIMIT_BYTES = 1024;

	/// <summary>Computes the hash of already normalized text.</summary>
	/// <param name="normalizedText">The normalized configuration text.</param>
	/// <returns>The 64-character upper-case hexadecimal SHA-256 hash.</returns>
	public static string Compute(string normalizedText)
	{
		ArgumentNullException.ThrowIfNull(normalizedText);

		return Compute(normalizedText.AsSpan());
	}

	/// <summary>Computes the hash of already normalized text.</summary>
	/// <param name="normalizedText">The normalized configuration text.</param>
	/// <returns>The 64-character upper-case hexadecimal SHA-256 hash.</returns>
	public static string Compute(ReadOnlySpan<char> normalizedText)
	{
		int byteCount = Encoding.UTF8.GetByteCount(normalizedText);
		byte[]? rented = null;
		Span<byte> buffer = byteCount <= STACK_LIMIT_BYTES
			? stackalloc byte[STACK_LIMIT_BYTES]
			: (rented = ArrayPool<byte>.Shared.Rent(byteCount));
		try
		{
			int written = Encoding.UTF8.GetBytes(normalizedText, buffer);
			Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
			SHA256.HashData(buffer[..written], hash);
			return Convert.ToHexString(hash);
		}
		finally
		{
			// The buffer holds configuration text (which contains secrets): clear it before the memory is reused.
			CryptographicOperations.ZeroMemory(buffer[..byteCount]);
			if (rented is not null)
			{
				ArrayPool<byte>.Shared.Return(rented);
			}
		}
	}

	/// <summary>Normalizes configuration text and computes its hash.</summary>
	/// <param name="rawText">The configuration text as read from the device.</param>
	/// <param name="deviceType">The device type key that selects platform patterns, or <see langword="null"/> to apply every family.</param>
	/// <param name="normalizer">The normalizer, which the caller names: the one that the container of the host hands to the client (<c>ConfigNormalizer</c> is registered by <c>AddNetTiller</c>), so that the hash is the one the client makes.</param>
	/// <returns>The 64-character upper-case hexadecimal SHA-256 hash of the normalized text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="normalizer"/> is <see langword="null"/>.</exception>
	public static string ComputeNormalized(string? rawText, string? deviceType, ConfigNormalizer normalizer)
	{
		ArgumentNullException.ThrowIfNull(normalizer);

		return Compute(normalizer.Normalize(rawText, deviceType));
	}

	/// <summary>Computes the keyed hash (HMAC-SHA256) of already normalized text.</summary>
	/// <param name="normalizedText">The normalized configuration text.</param>
	/// <param name="key">The key, at least <see cref="MINIMUM_KEY_LENGTH"/> bytes. It is only read: the method keeps no copy, and the caller may clear it afterwards.</param>
	/// <returns>The 64-character upper-case hexadecimal HMAC-SHA256 of the UTF-8 encoding of <paramref name="normalizedText"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="normalizedText"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="key"/> is shorter than <see cref="MINIMUM_KEY_LENGTH"/> bytes; the message is fixed text and never carries the key.</exception>
	public static string ComputeKeyed(string normalizedText, ReadOnlySpan<byte> key)
	{
		ArgumentNullException.ThrowIfNull(normalizedText);

		return ComputeKeyed(normalizedText.AsSpan(), key);
	}

	/// <summary>Computes the keyed hash (HMAC-SHA256) of already normalized text.</summary>
	/// <param name="normalizedText">The normalized configuration text.</param>
	/// <param name="key">The key, at least <see cref="MINIMUM_KEY_LENGTH"/> bytes. It is only read: the method keeps no copy, and the caller may clear it afterwards.</param>
	/// <returns>The 64-character upper-case hexadecimal HMAC-SHA256 of the UTF-8 encoding of <paramref name="normalizedText"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="key"/> is shorter than <see cref="MINIMUM_KEY_LENGTH"/> bytes; the message is fixed text and never carries the key.</exception>
	public static string ComputeKeyed(ReadOnlySpan<char> normalizedText, ReadOnlySpan<byte> key)
	{
		ThrowIfKeyTooShort(key);

		int byteCount = Encoding.UTF8.GetByteCount(normalizedText);
		byte[]? rented = null;
		Span<byte> buffer = byteCount <= STACK_LIMIT_BYTES
			? stackalloc byte[STACK_LIMIT_BYTES]
			: (rented = ArrayPool<byte>.Shared.Rent(byteCount));
		try
		{
			int written = Encoding.UTF8.GetBytes(normalizedText, buffer);
			Span<byte> hash = stackalloc byte[HMACSHA256.HashSizeInBytes];
			_ = HMACSHA256.HashData(key, buffer[..written], hash);
			return Convert.ToHexString(hash);
		}
		finally
		{
			// The buffer holds configuration text (which contains secrets): clear it before the memory is reused.
			CryptographicOperations.ZeroMemory(buffer[..byteCount]);
			if (rented is not null)
			{
				ArrayPool<byte>.Shared.Return(rented);
			}
		}
	}

	/// <summary>Normalizes configuration text and computes its keyed hash (HMAC-SHA256).</summary>
	/// <param name="rawText">The configuration text as read from the device.</param>
	/// <param name="key">The key, at least <see cref="MINIMUM_KEY_LENGTH"/> bytes.</param>
	/// <param name="deviceType">The device type key that selects platform patterns, or <see langword="null"/> to apply every family.</param>
	/// <param name="normalizer">The normalizer, which the caller names: the one that the container of the host hands to the client (<c>ConfigNormalizer</c> is registered by <c>AddNetTiller</c>), so that the hash is the one the client makes.</param>
	/// <returns>The 64-character upper-case hexadecimal HMAC-SHA256 of the normalized text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="normalizer"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="key"/> is shorter than <see cref="MINIMUM_KEY_LENGTH"/> bytes.</exception>
	public static string ComputeKeyedNormalized(string? rawText, ReadOnlySpan<byte> key, string? deviceType, ConfigNormalizer normalizer)
	{
		ArgumentNullException.ThrowIfNull(normalizer);
		ThrowIfKeyTooShort(key);

		return ComputeKeyed(normalizer.Normalize(rawText, deviceType), key);
	}

	/// <summary>Refuses a key that is too short to protect anything.</summary>
	/// <param name="key">The key.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is shorter than <see cref="MINIMUM_KEY_LENGTH"/> bytes; the message is fixed text.</exception>
	internal static void ThrowIfKeyTooShort(ReadOnlySpan<byte> key)
	{
		if (key.Length < MINIMUM_KEY_LENGTH)
		{
			throw new ArgumentException("The hash key is missing or shorter than ConfigHash.MINIMUM_KEY_LENGTH bytes.", nameof(key));
		}
	}

	/// <summary>Compares two hexadecimal hashes.</summary>
	/// <param name="left">The first hash.</param>
	/// <param name="right">The second hash.</param>
	/// <returns><see langword="true"/> when both are non-empty and equal, ignoring letter case (devices print lower-case digests).</returns>
	public static bool AreEqual(string? left, string? right) =>
		!string.IsNullOrEmpty(left) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
