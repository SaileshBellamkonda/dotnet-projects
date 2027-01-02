// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that runs its nodes once for every item of a collection.</summary>
public sealed record DefinitionForEachNode : DefinitionNode
{
	/// <summary>Gets the expression that gives the collection.</summary>
	/// <value>A JMESPath expression.</value>
	public required string Items { get; init; }

	/// <summary>Gets the largest number of items. A definition has to give it.</summary>
	/// <value>The number, or <see langword="null"/> when the document gives none.</value>
	public int? MaxItems { get; init; }

	/// <summary>Gets how many items run at the same time.</summary>
	/// <value>The number, or <see langword="null"/> when the document gives none.</value>
	public int? MaxParallel { get; init; }

	/// <summary>Gets the nodes that run for an item.</summary>
	/// <value>The nodes.</value>
	public required IReadOnlyList<DefinitionNode> Body { get; init; }
}
