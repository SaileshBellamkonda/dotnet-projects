// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Represents a selected project and why it was selected.
/// </summary>
public sealed record SelectedProject
{
	/// <summary>Gets the project.</summary>
	/// <value>The project file path.</value>
	public required string ProjectPath { get; init; }

	/// <summary>Gets the rule that selected the project.</summary>
	/// <value>The reason.</value>
	public required SelectionReason Reason { get; init; }

	/// <summary>Gets the explanation of the selection.</summary>
	/// <value>A short text, such as the changed file and the references that lead to the project.</value>
	public required string Detail { get; init; }
}
