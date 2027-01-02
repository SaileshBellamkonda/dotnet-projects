// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that waits for a time.</summary>
public sealed record DefinitionDelayNode : DefinitionNode
{
	/// <summary>Gets how long the node waits, written as an ISO 8601 duration.</summary>
	/// <value>The time.</value>
	public required TimeSpan Duration { get; init; }
}
