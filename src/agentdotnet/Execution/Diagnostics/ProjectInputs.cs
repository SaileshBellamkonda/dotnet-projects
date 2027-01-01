// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents a project whose diagnostics are wanted, with the changes they have to be newer than.
/// </summary>
public sealed record ProjectInputs
{
	/// <summary>Gets the project.</summary>
	/// <value>The full path of the project file.</value>
	public required string Project { get; init; }

	/// <summary>Gets the changed files that affect the project.</summary>
	/// <value>
	/// Full paths of the changed files of the project and of the projects it references, and of changed build-wide files; a
	/// deleted file is listed too. Empty by default.
	/// </value>
	public IReadOnlyList<string> ChangedFiles { get; init; } = [];
}
