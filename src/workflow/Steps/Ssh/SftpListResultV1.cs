// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The result of <c>Sftp/List</c>.</summary>
/// <param name="Entries">The entries that were found, in the order of the server.</param>
/// <param name="Truncated">Whether entries were left out: a limit was reached, or a sub folder turned into a link while it was listed.</param>
public record SftpListResultV1(
	IReadOnlyList<SftpEntryV1> Entries,
	bool Truncated) : BaseResult;
