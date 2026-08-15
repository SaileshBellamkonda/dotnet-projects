// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Releases every durable entity a critical section was holding.
/// </summary>
/// <remarks>
/// Emitted when the scope returned by the lock is disposed. Releases are sent to every member at once rather
/// than chained: nothing is being acquired, so there is no ordering to respect and no reason to make the last
/// entity wait for the first.
/// </remarks>
public sealed class ReleaseEntityLocksAction : WorkflowAction
{
	/// <summary>Gets the entity instance ids to release.</summary>
	public required IReadOnlyList<string> InstanceIds { get; init; }
}
