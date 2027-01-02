// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that waits for a person to decide.</summary>
public sealed record DefinitionApprovalNode : DefinitionNode
{
	/// <summary>Gets the approver group.</summary>
	/// <value>The group.</value>
	public required string Group { get; init; }

	/// <summary>Gets the text the approver sees.</summary>
	/// <value>The text or the expression that gives it, or <see langword="null"/>.</value>
	public DefinitionValue? Description { get; init; }

	/// <summary>Gets how long the node waits, written as an ISO 8601 duration.</summary>
	/// <value>The time, or <see langword="null"/> for no limit.</value>
	public TimeSpan? Timeout { get; init; }
}
