// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The kinds of change <see cref="WorkflowLiveEvent.ChangeKind"/> reports.</summary>
/// <remarks>
/// Mirrors the engine's own <c>WorkflowChangeKind</c>, which this client does not reference. A server that is newer may report a
/// kind that is not listed.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowChangeKindNames
{
	/// <summary>An instance was created, or replaced by a new execution of the same id.</summary>
	public const string CREATED = "Created";

	/// <summary>A turn of the instance was checkpointed: history, state or the steps it scheduled changed.</summary>
	public const string CHECKPOINTED = "Checkpointed";

	/// <summary>A worker claimed a step of the instance, so it reads as running.</summary>
	public const string STEP_CLAIMED = "StepClaimed";

	/// <summary>A step of the instance was completed and is gone from the step queue.</summary>
	public const string STEP_COMPLETED = "StepCompleted";

	/// <summary>A worker gave a step of the instance back, so it reads as queued again.</summary>
	public const string STEP_ABANDONED = "StepAbandoned";

	/// <summary>A decision on an approval of the instance was accepted.</summary>
	public const string APPROVAL_RESOLVED = "ApprovalResolved";
}
