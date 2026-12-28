// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/List</c>.</summary>
/// <param name="Entries">The entries that were found.</param>
/// <param name="Truncated">Whether there are more entries than were returned.</param>
public sealed record FileListResultV1(
	IReadOnlyList<FileEntryV1> Entries,
	bool Truncated) : BaseResult;
