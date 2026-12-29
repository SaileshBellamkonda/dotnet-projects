// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Steps.Crypto.Internal;

/// <summary>Turns the text of a request into bytes and bytes into the text of a result.</summary>
internal static class CryptoCodec
{
	// Refuses a lone surrogate, which the default encoding replaces, so that two different texts would have one digest
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Reads the data of a request, without taking more bytes than the limit allows.</summary>
	/// <param name="data">The data.</param>
	/// <param name="encoding">How the data is written.</param>
	/// <param name="maxBytes">The most bytes the data may have.</param>
	/// <returns>The bytes.</returns>
	/// <exception cref="StepFailureException">The data is missing, is not valid for its encoding or passes the limit.</exception>
	public static byte[] ReadData(string? data, CryptoDataEncoding encoding, int maxBytes)
	{
		if (data is null)
		{
			throw Refusal.Because("The data is missing.");
		}

		switch (encoding)
		{
			case CryptoDataEncoding.Utf8:
				// A character is at least one byte, so a long text is refused before it is counted
				if (data.Length > maxBytes)
				{
					throw TooLarge(maxBytes);
				}

				try
				{
					return _strictUtf8.GetByteCount(data) > maxBytes ? throw TooLarge(maxBytes) : _strictUtf8.GetBytes(data);
				}
				catch (EncoderFallbackException)
				{
					// The exception quotes the character, so it is not kept
					throw Refusal.Because("The data is not valid Unicode text.");
				}

			case CryptoDataEncoding.Base64:
				if (!Base64.IsValid(data, out int length))
				{
					throw Refusal.Because("The data is not valid Base64.");
				}

				return length > maxBytes ? throw TooLarge(maxBytes) : Convert.FromBase64String(data);

			default:
				throw Refusal.Because("The data encoding is not one that the Crypto steps know.");
		}
	}

	/// <summary>Gets the bytes of a key from the text of its secret, which the caller clears after use.</summary>
	/// <param name="secret">The text of the secret.</param>
	/// <returns>The UTF-8 bytes, or <see langword="null"/> when the text is not valid Unicode.</returns>
	public static byte[]? ReadKey(string secret)
	{
		try
		{
			return _strictUtf8.GetBytes(secret);
		}
		catch (EncoderFallbackException)
		{
			return null;
		}
	}

	/// <summary>Writes the bytes of a result.</summary>
	/// <param name="bytes">The bytes.</param>
	/// <param name="encoding">How to write them.</param>
	/// <returns>The text.</returns>
	/// <exception cref="StepFailureException">The encoding is unknown.</exception>
	public static string Write(byte[] bytes, CryptoOutputEncoding encoding) => encoding switch
	{
		CryptoOutputEncoding.Base64 => Convert.ToBase64String(bytes),
		CryptoOutputEncoding.Base64Url => Base64Url.EncodeToString(bytes),
		CryptoOutputEncoding.Hex => Convert.ToHexStringLower(bytes),
		_ => throw UnknownOutputEncoding(),
	};

	/// <summary>Reads a code or a signature that is to be checked.</summary>
	/// <param name="text">The text of the code or signature.</param>
	/// <param name="encoding">How the text is written.</param>
	/// <param name="destination">Takes the bytes; a text with more bytes than it holds is not read.</param>
	/// <param name="written">The number of bytes read.</param>
	/// <returns><see langword="false"/> when the text is missing, is not valid for its encoding or is too long.</returns>
	/// <exception cref="StepFailureException">The encoding is unknown.</exception>
	public static bool TryRead(string? text, CryptoOutputEncoding encoding, Span<byte> destination, out int written)
	{
		ReadOnlySpan<char> characters = text;
		written = 0;
		return encoding switch
		{
			CryptoOutputEncoding.Base64 => Convert.TryFromBase64Chars(characters, destination, out written),
			// The decoder throws on invalid text, so the text is checked first
			CryptoOutputEncoding.Base64Url => Base64Url.IsValid(characters) && Base64Url.TryDecodeFromChars(characters, destination, out written),
			CryptoOutputEncoding.Hex => Convert.FromHexString(characters, destination, out _, out written) == OperationStatus.Done,
			_ => throw UnknownOutputEncoding(),
		};
	}

	/// <summary>Gets the name of a hash.</summary>
	/// <param name="algorithm">The hash of a request.</param>
	/// <returns>The <see cref="HashAlgorithmName"/>.</returns>
	/// <exception cref="StepFailureException">The algorithm is unknown.</exception>
	public static HashAlgorithmName HashName(CryptoHashAlgorithm algorithm) => algorithm switch
	{
		CryptoHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
		CryptoHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
		CryptoHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
		_ => throw Refusal.Because("The algorithm is not one that the Crypto steps know."),
	};

	private static StepFailureException TooLarge(int maxBytes) => Refusal.Because($"The data is larger than {maxBytes} bytes.");

	private static StepFailureException UnknownOutputEncoding() => Refusal.Because("The output encoding is not one that the Crypto steps know.");
}
