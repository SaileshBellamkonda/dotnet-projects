// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Identifies one execution of one workflow instance.
/// </summary>
/// <remarks>
/// A workflow <em>instance</em> is addressed by <see cref="InstanceId"/> alone and persists across
/// continue-as-new transitions; each individual continue-as-new execution of that instance gets its own
/// <see cref="ExecutionId"/>. Both fields already camelCase to the wire names the goldens pin
/// (<c>instanceId</c>/<c>executionId</c>), so this type needs no <c>[JsonPropertyName]</c> pins of its own —
/// only the properties on other types that reference it are renamed.
/// </remarks>
public sealed record WorkflowInstanceId
{
	/// <summary>Gets the identifier shared by every execution of this workflow instance.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier unique to this specific execution of the instance, or <see langword="null"/> when addressing the instance without pinning to one execution.</summary>
	/// <remarks>
	/// <see langword="null"/> is real, load-bearing state, not an omission: operations that must reach whichever
	/// execution is <em>currently</em> running (terminate, suspend, resume, raise external event) address an
	/// instance by <see cref="InstanceId"/> alone, leaving the specific execution for the storage provider to
	/// resolve at delivery time — confirmed against this repo's own <c>Workflow.Store.PostgreSQL</c>, which
	/// already constructs and persists execution-id-less instance references for exactly this reason (e.g. a
	/// sub-workflow's parent linkage, whose schema doesn't always carry the parent's execution id).
	/// </remarks>
	public string? ExecutionId { get; init; }
}
