// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <content>The default directory and the reading of the free-space table.</content>
internal sealed partial class LinuxFileTransferCommandSet
{
	/// <summary>The directory that holds a file when neither the request nor the path names one: the Filesystem Hierarchy Standard keeps <c>/var/tmp</c> for temporary files that survive a reboot.</summary>
	private const string DEFAULT_DIRECTORY = "/var/tmp";

	/// <summary>The word that starts the header of the table printed by <c>df -Pk</c>.</summary>
	private const string TABLE_HEADER_FIRST_WORD = "Filesystem";

	/// <summary>The word in the header of the table that names the column of the free blocks.</summary>
	private const string TABLE_HEADER_FREE_COLUMN = "Avail";

	/// <inheritdoc/>
	public override string? DefaultFileSystem => DEFAULT_DIRECTORY;

	/// <summary>Tells whether a line of the reply to <c>df -Pk</c> is anything other than the header of the table.</summary>
	/// <param name="line">The line, trimmed.</param>
	/// <returns><see langword="false"/> for the header, which holds both words in capitalised form, and <see langword="true"/> for every other line.</returns>
	/// <remarks>A header in another language, or one without the free column, is not a header, so a table that cannot be read the same way everywhere is not read at all.</remarks>
	private static bool IsNotHeaderLine(string line) =>
		!(line.Contains(TABLE_HEADER_FIRST_WORD, StringComparison.Ordinal) && line.Contains(TABLE_HEADER_FREE_COLUMN, StringComparison.Ordinal));
}
