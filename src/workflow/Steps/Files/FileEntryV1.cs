// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>A file or folder found by <c>Files/List</c>.</summary>
/// <param name="Name">The name without the folder.</param>
/// <param name="FullPath">The full path.</param>
/// <param name="IsDirectory">Whether the entry is a folder.</param>
/// <param name="Size">The size in bytes; 0 for a folder.</param>
/// <param name="ModifiedAt">When the entry was last written, in UTC.</param>
public sealed record FileEntryV1(
	string Name,
	string FullPath,
	bool IsDirectory,
	long Size,
	DateTimeOffset ModifiedAt);
