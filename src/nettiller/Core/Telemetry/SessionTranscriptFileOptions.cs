// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The options of <see cref="FileSessionTranscriptSink"/>: where transcripts go and how large they can grow.
/// </summary>
/// <remarks>
/// <para>
/// A session writes at most <see cref="MaxFilesPerSession"/> files of at most <see cref="MaxFileBytes"/> bytes each; when the last file is full, the transcript ends with a marker and drops the rest. The directory is
/// the root every file is confined to (see <see cref="FileSessionTranscriptSink"/>), so give it a directory that only trusted principals can write.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class SessionTranscriptFileOptions
{
	/// <summary>The default value of <see cref="MaxFileBytes"/>: 4 MiB.</summary>
	public const int DEFAULT_MAX_FILE_BYTES = 4 * 1024 * 1024;

	/// <summary>The default value of <see cref="MaxFilesPerSession"/>.</summary>
	public const int DEFAULT_MAX_FILES_PER_SESSION = 4;

	/// <summary>The default value of <see cref="MaxEntryChars"/>: 16 Ki characters.</summary>
	public const int DEFAULT_MAX_ENTRY_CHARS = 16 * 1024;

	/// <summary>Gets the directory that receives the transcripts. It is created when the first transcript is written.</summary>
	/// <value>An absolute path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the largest size of one file, in bytes.</summary>
	/// <value>From 4096 bytes to 1 GiB; <see cref="DEFAULT_MAX_FILE_BYTES"/> by default.</value>
	public int MaxFileBytes { get; init; } = DEFAULT_MAX_FILE_BYTES;

	/// <summary>Gets the most files one session writes before its transcript ends.</summary>
	/// <value>From 1 to 64; <see cref="DEFAULT_MAX_FILES_PER_SESSION"/> by default.</value>
	public int MaxFilesPerSession { get; init; } = DEFAULT_MAX_FILES_PER_SESSION;

	/// <summary>Gets the most characters of the text of one entry; longer text is cut and the entry records its original length.</summary>
	/// <value>From 16 to 1 Mi characters; <see cref="DEFAULT_MAX_ENTRY_CHARS"/> by default. The sink may cut an entry shorter so that it fits a file.</value>
	public int MaxEntryChars { get; init; } = DEFAULT_MAX_ENTRY_CHARS;
}
