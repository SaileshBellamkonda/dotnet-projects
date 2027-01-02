// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that waits for an external event.</summary>
public sealed record DefinitionEventNode : DefinitionNode
{
	/// <summary>Gets the event name.</summary>
	/// <value>The event name.</value>
	public required string Name { get; init; }

	/// <summary>Gets how long the node waits, written as an ISO 8601 duration.</summary>
	/// <value>The time, or <see langword="null"/> for no limit.</value>
	public TimeSpan? Timeout { get; init; }
}
