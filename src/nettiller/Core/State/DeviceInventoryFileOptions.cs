// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The options of <see cref="FileDeviceInventorySource"/>: which file to read, the root it is confined to, and how large the file and its entries may be.
/// </summary>
/// <remarks>
/// <para>
/// The file is read from <see cref="Root"/> and nowhere else (see <see cref="FileDeviceInventorySource"/>), so give the root a directory that only trusted principals can write. The limits bound what one listing can cost:
/// a file over <see cref="MaxFileBytes"/> is not read, and a file with more than <see cref="MaxEntries"/> entries or a field longer than <see cref="MaxFieldChars"/> characters is refused whole.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class DeviceInventoryFileOptions
{
	/// <summary>The default value of <see cref="Name"/>.</summary>
	public const string DEFAULT_NAME = "file";

	/// <summary>The default value of <see cref="MaxFileBytes"/>: 4 MiB.</summary>
	public const int DEFAULT_MAX_FILE_BYTES = 4 * 1024 * 1024;

	/// <summary>The default value of <see cref="MaxEntries"/>.</summary>
	public const int DEFAULT_MAX_ENTRIES = 10_000;

	/// <summary>The default value of <see cref="MaxFieldChars"/>: 1 Ki characters.</summary>
	public const int DEFAULT_MAX_FIELD_CHARS = 1024;

	/// <summary>Gets the directory the inventory file is confined to.</summary>
	/// <value>An absolute path to a directory that exists when the file is read.</value>
	public required string Root { get; init; }

	/// <summary>Gets the inventory file.</summary>
	/// <value>A path relative to <see cref="Root"/>, or an absolute path inside it. The extension decides the format: <c>.json</c> or <c>.csv</c>, ignoring case.</value>
	public required string Path { get; init; }

	/// <summary>Gets the name of the source (<see cref="IDeviceInventorySource.Name"/>).</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores; <see cref="DEFAULT_NAME"/> by default. Give each file source of a container its own name.</value>
	public string Name { get; init; } = DEFAULT_NAME;

	/// <summary>Gets the largest size of the file, in bytes.</summary>
	/// <value>From 64 bytes to 64 MiB; <see cref="DEFAULT_MAX_FILE_BYTES"/> by default.</value>
	public int MaxFileBytes { get; init; } = DEFAULT_MAX_FILE_BYTES;

	/// <summary>Gets the most entries the file may hold.</summary>
	/// <value>From 1 to 1,000,000; <see cref="DEFAULT_MAX_ENTRIES"/> by default.</value>
	public int MaxEntries { get; init; } = DEFAULT_MAX_ENTRIES;

	/// <summary>Gets the most characters of one field: a name, a host, an attribute key or an attribute value.</summary>
	/// <value>From 16 to 65,536 characters; <see cref="DEFAULT_MAX_FIELD_CHARS"/> by default.</value>
	public int MaxFieldChars { get; init; } = DEFAULT_MAX_FIELD_CHARS;
}
