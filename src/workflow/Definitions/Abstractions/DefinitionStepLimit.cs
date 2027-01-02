// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>The limit and priority that the steps matching a name pattern are scheduled with.</summary>
public sealed record DefinitionStepLimit
{
	/// <summary>Gets the name pattern of the steps.</summary>
	/// <value>The pattern.</value>
	public required string Step { get; init; }

	/// <summary>Gets the name of the limit.</summary>
	/// <value>The limit name, or <see langword="null"/> for no limit.</value>
	public string? Limit { get; init; }

	/// <summary>Gets the priority.</summary>
	/// <value>The priority, <see cref="WorkflowStepPriority.Normal"/> by default.</value>
	public WorkflowStepPriority Priority { get; init; } = WorkflowStepPriority.Normal;
}
