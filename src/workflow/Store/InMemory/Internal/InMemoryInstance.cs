// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The dispatch state of an instance: its current execution, when it can be claimed and who holds its lease.
/// </summary>
/// <param name="instanceId">The instance id.</param>
internal sealed class InMemoryInstance(string instanceId)
{
	/// <summary>Gets the instance id.</summary>
	internal string InstanceId { get; } = instanceId;

	/// <summary>Gets a value indicating whether the id is that of an entity, <c>@name@key</c>.</summary>
	internal bool IsEntity { get; } = IsEntityId(instanceId);

	/// <summary>Gets or sets the id of the current execution.</summary>
	internal required string CurrentExecutionId { get; set; }

	/// <summary>Gets or sets when the current execution was created.</summary>
	internal required DateTime CurrentExecutionCreatedAt { get; set; }

	/// <summary>Gets or sets the status of the current execution.</summary>
	internal WorkflowStatus Status { get; set; } = WorkflowStatus.Pending;

	/// <summary>Gets or sets a value indicating whether listings leave the instance out.</summary>
	internal bool IsHidden { get; set; }

	/// <summary>Gets or sets the fairness key the instance was created with, or <see langword="null"/>.</summary>
	internal string? FairnessKey { get; set; }

	/// <summary>Gets or sets when the oldest queued message of the instance can be delivered.</summary>
	internal DateTime? PendingAt { get; set; }

	/// <summary>Gets or sets when the instance can be claimed; <see langword="null"/> while it has nothing to do.</summary>
	internal DateTime? VisibleAt { get; set; }

	/// <summary>Gets or sets the token of the lease, or <see langword="null"/> when nobody holds the instance.</summary>
	internal Guid? LockToken { get; set; }

	/// <summary>Gets or sets when the lease runs out.</summary>
	internal DateTime? LockedUntil { get; set; }

	/// <summary>Gets or sets the number of claims since the last checkpoint.</summary>
	internal int DequeueCount { get; set; }

	/// <summary>Tells whether an instance id is that of an entity.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns><see langword="true"/> for an id of the form <c>@name@key</c>.</returns>
	internal static bool IsEntityId(string instanceId) => instanceId.StartsWith('@') && instanceId.IndexOf('@', 1) > 0;
}
