// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node of a definition.</summary>
public abstract record DefinitionNode
{
	/// <summary>Gets the id of the node.</summary>
	/// <value>The id, unique in the whole document.</value>
	public required string Id { get; init; }
}
