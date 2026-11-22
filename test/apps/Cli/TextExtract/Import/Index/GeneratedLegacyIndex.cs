// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>A generated legacy index, in the form of its lines, together with the catalog it must be converted to.</summary>
/// <param name="LegacyLines">The lines of the legacy index, without terminators, the column header line included.</param>
/// <param name="ByteOrderMark">Whether the text starts with a byte-order mark.</param>
/// <param name="BodyLines">The lines that follow <c>catalog 1</c> and its blank line in the converted catalog: blank lines, comments and entries.</param>
/// <param name="Entries">The entries, in order.</param>
internal sealed record GeneratedLegacyIndex(
	IReadOnlyList<string> LegacyLines,
	bool ByteOrderMark,
	IReadOnlyList<string> BodyLines,
	IReadOnlyList<GeneratedIndexEntry> Entries)
{
	/// <summary>The converted catalog without the notice.</summary>
	internal string ExpectedText => "catalog 1\n\n" + string.Concat(BodyLines.Select(static line => line + "\n"));

	/// <summary>Writes the legacy text with the given line terminator.</summary>
	/// <param name="terminator">The terminator: LF, CR LF or a lone CR.</param>
	/// <param name="finalTerminator">Whether the last line is ended by a terminator.</param>
	/// <returns>The legacy text.</returns>
	internal string Render(string terminator, bool finalTerminator)
	{
		ArgumentNullException.ThrowIfNull(terminator);
		return (ByteOrderMark ? "\uFEFF" : string.Empty) + string.Join(terminator, LegacyLines) + (finalTerminator ? terminator : string.Empty);
	}
}
