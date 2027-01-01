// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// Represents the result of a check, capped in size and with secrets redacted.
/// </summary>
public sealed record CheckReport
{
	/// <summary>Gets the outcome and the grouped diagnostics.</summary>
	/// <value>The report.</value>
	public required DiagnosticReport Diagnostics { get; init; }

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The full path, or <see langword="null"/> when no workspace was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>Gets the number of changed files.</summary>
	/// <value>The count.</value>
	public int ChangedFiles { get; init; }

	/// <summary>Gets the number of projects the check covers.</summary>
	/// <value>The count.</value>
	public int CheckedProjects { get; init; }

	/// <summary>Gets changed files that no project owns and that select none.</summary>
	/// <value>The first of them.</value>
	public IReadOnlyList<string> UnownedFiles { get; init; } = [];

	/// <summary>Gets the number of unowned files that <see cref="UnownedFiles"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedUnownedFiles { get; init; }

	/// <summary>Gets the log of the build.</summary>
	/// <value>The file path, or <see langword="null"/> when nothing was built.</value>
	public string? LogPath { get; init; }
}
