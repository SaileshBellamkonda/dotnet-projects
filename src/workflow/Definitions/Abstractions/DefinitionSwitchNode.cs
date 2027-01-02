// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that runs the first case whose condition holds.</summary>
public sealed record DefinitionSwitchNode : DefinitionNode
{
	/// <summary>Gets the cases in the order they are tried.</summary>
	/// <value>The cases.</value>
	public required IReadOnlyList<DefinitionSwitchCase> Cases { get; init; }

	/// <summary>Gets the nodes that run when no case holds, written as <c>default</c>.</summary>
	/// <value>The nodes, empty when there are none.</value>
	public IReadOnlyList<DefinitionNode> DefaultBody { get; init; } = [];
}
