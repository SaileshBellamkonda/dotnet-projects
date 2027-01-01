// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Specifies how a file changed.
/// </summary>
public enum ChangeKind
{
	/// <summary>The file is new and git tracks it.</summary>
	Added,

	/// <summary>The content or the type of the file changed, or the file has a merge conflict.</summary>
	Modified,

	/// <summary>The file was removed.</summary>
	Deleted,

	/// <summary>The file has a new path.</summary>
	Renamed,

	/// <summary>The file is new, and git neither tracks nor ignores it.</summary>
	Untracked,
}
