// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that runs its branches at the same time.</summary>
public sealed record DefinitionParallelNode : DefinitionNode
{
	/// <summary>Gets the branches, one node each. A <see cref="DefinitionSequenceNode"/> makes a branch of several steps.</summary>
	/// <value>The branches.</value>
	public required IReadOnlyList<DefinitionNode> Branches { get; init; }
}
