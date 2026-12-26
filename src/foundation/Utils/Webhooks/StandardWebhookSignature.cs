// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Utils.Webhooks;

/// <summary>Signs and verifies messages with the symmetric signature of the Standard Webhooks specification.</summary>
/// <remarks>
/// <para>
/// The signed content is <c>{id}.{timestamp}.{body}</c> and the signature is <c>v1,</c> followed by the base64 of its
/// HMAC-SHA256. A secret is the base64 of the key, with or without the <c>whsec_</c> prefix. A message identifier holds no
/// full stop, so the signed content splits in one way only.
/// </para>
/// <para>
/// Verification says nothing about the age of a message. A receiver also has to refuse a timestamp that is too far from
/// its own clock.
/// </para>
/// </remarks>
public static class StandardWebhookSignature
{
	private const string SECRET_PREFIX = "whsec_";
	private const string SIGNATURE_PREFIX = "v1,";

	/// <summary>Signs one message.</summary>
	/// <param name="secret">The secret.</param>
	/// <param name="messageId">The identifier of the message, without a full stop.</param>
	/// <param name="timestamp">The time of sending in Unix seconds.</param>
	/// <param name="body">The body exactly as it is sent.</param>
	/// <returns>The signature, ready for the <c>webhook-signature</c> header.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="secret"/> or <paramref name="messageId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="secret"/> or <paramref name="messageId"/> is empty, or the identifier holds a full stop.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timestamp"/> is negative.</exception>
	/// <exception cref="FormatException">Thrown when <paramref name="secret"/> is not base64 or holds no key.</exception>
	public static string Sign(string secret, string messageId, long timestamp, ReadOnlySpan<byte> body)
	{
		ArgumentException.ThrowIfNullOrEmpty(secret);
		ArgumentException.ThrowIfNullOrEmpty(messageId);
		ArgumentOutOfRangeException.ThrowIfNegative(timestamp);
		if (messageId.Contains('.', StringComparison.Ordinal))
		{
			throw new ArgumentException("The message identifier must not hold a full stop.", nameof(messageId));
		}

		Span<byte> hash = stackalloc byte[HMACSHA256.HashSizeInBytes];
		ComputeHash(DecodeKey(secret), messageId, timestamp.ToString(CultureInfo.InvariantCulture), body, hash);
		return SIGNATURE_PREFIX + Convert.ToBase64String(hash);
	}

	/// <summary>Checks the signatures of one message, comparing in fixed time.</summary>
	/// <param name="secret">The secret.</param>
	/// <param name="messageId">The <c>webhook-id</c> header.</param>
	/// <param name="timestamp">The <c>webhook-timestamp</c> header, as received.</param>
	/// <param name="body">The body exactly as received.</param>
	/// <param name="signatures">The <c>webhook-signature</c> header: one signature, or several separated by spaces.</param>
	/// <returns>
	/// <see langword="true"/> when one signature matches; otherwise, <see langword="false"/>, also for an identifier with a
	/// full stop and a timestamp that is not all digits.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="secret"/> is empty.</exception>
	/// <exception cref="FormatException">Thrown when <paramref name="secret"/> is not base64 or holds no key.</exception>
	public static bool Verify(string secret, string messageId, string timestamp, ReadOnlySpan<byte> body, string signatures)
	{
		ArgumentException.ThrowIfNullOrEmpty(secret);
		ArgumentNullException.ThrowIfNull(messageId);
		ArgumentNullException.ThrowIfNull(timestamp);
		ArgumentNullException.ThrowIfNull(signatures);

		byte[] key = DecodeKey(secret);
		if (messageId.Length == 0 || messageId.Contains('.', StringComparison.Ordinal) || timestamp.Length == 0 || !timestamp.All(char.IsAsciiDigit))
		{
			return false;
		}

		Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
		ComputeHash(key, messageId, timestamp, body, expected);

		Span<byte> candidate = stackalloc byte[HMACSHA256.HashSizeInBytes];
		foreach (string signature in signatures.Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			if (signature.StartsWith(SIGNATURE_PREFIX, StringComparison.Ordinal)
				&& Convert.TryFromBase64Chars(signature.AsSpan(SIGNATURE_PREFIX.Length), candidate, out int length)
				&& length == candidate.Length
				&& CryptographicOperations.FixedTimeEquals(candidate, expected))
			{
				return true;
			}
		}

		return false;
	}

	private static byte[] DecodeKey(string secret)
	{
		byte[] key = Convert.FromBase64String(secret.StartsWith(SECRET_PREFIX, StringComparison.Ordinal) ? secret[SECRET_PREFIX.Length..] : secret);

		// Anyone can sign with an empty key.
		return key.Length > 0 ? key : throw new FormatException("The secret holds no key.");
	}

	private static void ComputeHash(byte[] key, string messageId, string timestamp, ReadOnlySpan<byte> body, Span<byte> destination)
	{
		using IncrementalHash hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
		hmac.AppendData(Encoding.UTF8.GetBytes($"{messageId}.{timestamp}."));
		hmac.AppendData(body);
		_ = hmac.GetHashAndReset(destination);
	}
}
