// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Represents the projects selected for a change.
/// </summary>
public sealed record SelectionResult
{
	/// <summary>Gets the selected projects.</summary>
	/// <value>The projects with their reasons.</value>
	public required IReadOnlyList<SelectedProject> Projects { get; init; }

	/// <summary>Gets why the selection was widened to every project.</summary>
	/// <value>The explanation, or <see langword="null"/> when the selection was not widened.</value>
	public string? SelectedAllReason { get; init; }

	/// <summary>Gets a value indicating whether every project was selected.</summary>
	/// <value><see langword="true"/> when <see cref="SelectedAllReason"/> is set.</value>
	public bool SelectedAll => SelectedAllReason is not null;
}
