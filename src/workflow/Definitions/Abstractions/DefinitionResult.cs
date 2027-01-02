// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>The outcome of publishing or retiring a definition.</summary>
public sealed record DefinitionResult
{
	/// <summary>Gets the version that was published or retired.</summary>
	/// <value>
	/// The version, or <see langword="null"/> when the call was refused, or when the version to retire does not exist.
	/// </value>
	public WorkflowDefinitionVersion? Version { get; init; }

	/// <summary>Gets why the call was refused.</summary>
	/// <value>The problems, empty when the call was not refused.</value>
	public IReadOnlyList<DefinitionProblem> Problems { get; init; } = [];
}
