// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The options of <see cref="FileDeviceLifecycleSource"/>: which file to read, the root it is confined to, and how large the file and its rows may be.
/// </summary>
/// <remarks>
/// <para>
/// The file is read from <see cref="Root"/> and nowhere else, so give the root a directory that only trusted principals can write. A file over <see cref="MaxFileBytes"/> is not read, and a file with more than
/// <see cref="MaxRows"/> rows or a field longer than <see cref="MaxFieldChars"/> characters is refused whole.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class DeviceLifecycleFileOptions
{
	/// <summary>The default value of <see cref="Name"/>.</summary>
	public const string DEFAULT_NAME = "file";

	/// <summary>The default value of <see cref="MaxFileBytes"/>: 4 MiB.</summary>
	public const int DEFAULT_MAX_FILE_BYTES = 4 * 1024 * 1024;

	/// <summary>The default value of <see cref="MaxRows"/>.</summary>
	public const int DEFAULT_MAX_ROWS = 10_000;

	/// <summary>The default value of <see cref="MaxFieldChars"/>: 1 Ki characters.</summary>
	public const int DEFAULT_MAX_FIELD_CHARS = 1024;

	/// <summary>Gets the directory the lifecycle file is confined to.</summary>
	/// <value>An absolute path to a directory that exists when the file is read.</value>
	public required string Root { get; init; }

	/// <summary>Gets the lifecycle file.</summary>
	/// <value>A path relative to <see cref="Root"/>, or an absolute path inside it. The extension decides the format: <c>.json</c> or <c>.csv</c>, ignoring case.</value>
	public required string Path { get; init; }

	/// <summary>Gets the name of the source (<see cref="IDeviceLifecycleSource.Name"/>).</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores; <see cref="DEFAULT_NAME"/> by default.</value>
	public string Name { get; init; } = DEFAULT_NAME;

	/// <summary>Gets the largest size of the file, in bytes.</summary>
	/// <value>From 64 bytes to 64 MiB; <see cref="DEFAULT_MAX_FILE_BYTES"/> by default.</value>
	public int MaxFileBytes { get; init; } = DEFAULT_MAX_FILE_BYTES;

	/// <summary>Gets the most rows the file may hold, rows that are skipped included.</summary>
	/// <value>From 1 to 1,000,000; <see cref="DEFAULT_MAX_ROWS"/> by default.</value>
	public int MaxRows { get; init; } = DEFAULT_MAX_ROWS;

	/// <summary>Gets the most characters of one field.</summary>
	/// <value>From 16 to 65,536 characters; <see cref="DEFAULT_MAX_FIELD_CHARS"/> by default.</value>
	public int MaxFieldChars { get; init; } = DEFAULT_MAX_FIELD_CHARS;
}
