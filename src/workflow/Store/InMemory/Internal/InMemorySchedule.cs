// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A schedule of a hub: what callers see of it, and when the scheduler can act on it.
/// </summary>
internal sealed class InMemorySchedule
{
	/// <summary>Gets or sets the schedule. It is replaced, not changed, when it moves on, and never handed out.</summary>
	internal required WorkflowSchedule State { get; set; }

	/// <summary>Gets or sets when the schedule can next be claimed; <see langword="null"/> for never.</summary>
	internal DateTime? NextActionAt { get; set; }

	/// <summary>Gets or sets the token of the lease, or <see langword="null"/> when nobody holds the schedule.</summary>
	internal Guid? LockToken { get; set; }

	/// <summary>Gets or sets when the lease runs out.</summary>
	internal DateTime? LockedUntil { get; set; }
}
