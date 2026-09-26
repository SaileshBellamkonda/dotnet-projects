// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The two ways the converter turns bytes into text and text into bytes: strictly decoding a file, and encoding without a
/// byte-order mark.
/// </summary>
/// <remarks>
/// <para>
/// Neither goes through a reader or a writer, so no byte-order mark is detected or written and no line end is
/// translated: the characters are exactly the characters of the bytes and the other way round.
/// </para>
/// </remarks>
internal static class TextEncodings
{
	private static readonly UTF8Encoding _plain = new(encoderShouldEmitUTF8Identifier: false);

	private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>
	/// Encodes text as UTF-8 without a byte-order mark.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The bytes of the text.</returns>
	internal static byte[] Encode(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return _plain.GetBytes(text);
	}

	/// <summary>
	/// Decodes bytes as UTF-8, refusing invalid sequences.
	/// </summary>
	/// <param name="bytes">The bytes of a file.</param>
	/// <param name="text">
	/// The text when the bytes are valid UTF-8; otherwise <see langword="null"/>. A leading byte-order mark is kept as the
	/// character U+FEFF; the importer drops it.
	/// </param>
	/// <returns><see langword="true"/> when the bytes are valid UTF-8.</returns>
	internal static bool TryDecode(byte[] bytes, [NotNullWhen(true)] out string? text)
	{
		ArgumentNullException.ThrowIfNull(bytes);

		try
		{
			text = _strict.GetString(bytes);
			return true;
		}
		catch (DecoderFallbackException)
		{
			text = null;
			return false;
		}
	}
}
