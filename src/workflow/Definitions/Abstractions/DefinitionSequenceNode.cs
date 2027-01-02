// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that runs its nodes in order.</summary>
public sealed record DefinitionSequenceNode : DefinitionNode
{
	/// <summary>Gets the nodes.</summary>
	/// <value>The nodes.</value>
	public required IReadOnlyList<DefinitionNode> Body { get; init; }
}
