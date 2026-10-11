// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Reads files as strict UTF-8 for the conformance tests (section 4 of docs/dev/textextract/converter-spec.md and section 11.1 of the TextExtract internals specification): invalid bytes are an error, a byte-order mark is
/// not dropped and no line ending is changed, so that the engine sees exactly what is in the file.
/// </summary>
internal static class Utf8Text
{
	private static readonly UTF8Encoding STRICT = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Decodes bytes as UTF-8.</summary>
	/// <param name="bytes">The bytes.</param>
	/// <returns>The text; a byte-order mark, if the bytes start with one, is the character U+FEFF.</returns>
	/// <exception cref="DecoderFallbackException">The bytes are not valid UTF-8.</exception>
	internal static string Decode(byte[] bytes)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		return STRICT.GetString(bytes);
	}

	/// <summary>Reads a file as UTF-8 without any conversion.</summary>
	/// <param name="path">The path of the file.</param>
	/// <returns>The text of the file.</returns>
	/// <exception cref="DecoderFallbackException">The file is not valid UTF-8.</exception>
	internal static string ReadAllText(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		return Decode(File.ReadAllBytes(path));
	}
}
