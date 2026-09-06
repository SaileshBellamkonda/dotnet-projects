// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The two things both inventory formats do to the bytes of a file before they read it: drop a UTF-8 byte order mark, and notice that nothing is left.
/// </summary>
internal static class InventoryText
{
	private static readonly byte[] _byteOrderMark = [0xEF, 0xBB, 0xBF];

	private static readonly SearchValues<byte> _whitespace = SearchValues.Create("\t\n\r "u8);

	/// <summary>Drops a UTF-8 byte order mark.</summary>
	/// <param name="content">The bytes of the file.</param>
	/// <returns><paramref name="content"/> without a leading byte order mark.</returns>
	internal static ReadOnlyMemory<byte> WithoutByteOrderMark(ReadOnlyMemory<byte> content) =>
		content.Span.StartsWith(_byteOrderMark) ? content[_byteOrderMark.Length..] : content;

	/// <summary>Tests whether the text holds nothing but spaces, tabs and line breaks.</summary>
	/// <param name="content">The bytes of the file, without a byte order mark.</param>
	/// <returns><see langword="true"/> when the file has no entry to read, not even a header.</returns>
	internal static bool IsBlank(ReadOnlySpan<byte> content) => content.IndexOfAnyExcept(_whitespace) < 0;
}
