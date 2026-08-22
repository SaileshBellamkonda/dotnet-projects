// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>An execution's deadline. It decorates the start node instead of appearing as a timer of its own.</summary>
public sealed record RunGraphDeadline
{
	/// <summary>Gets the instant the execution must have finished by.</summary>
	public required DateTimeOffset DueAt { get; init; }

	/// <summary>Gets whether the deadline fired before the execution ended.</summary>
	public bool IsExceeded { get; init; }
}
