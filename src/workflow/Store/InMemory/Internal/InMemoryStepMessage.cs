// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A scheduled step and its lease.
/// </summary>
internal sealed class InMemoryStepMessage
{
	/// <summary>Gets the id of the message.</summary>
	internal required Guid Id { get; init; }

	/// <summary>Gets the place of the step in the order steps were scheduled in.</summary>
	internal required long Sequence { get; init; }

	/// <summary>Gets the instance that scheduled the step.</summary>
	internal required string InstanceId { get; init; }

	/// <summary>Gets the execution that scheduled the step.</summary>
	internal required string ExecutionId { get; init; }

	/// <summary>Gets the serialized step.</summary>
	internal required string Payload { get; init; }

	/// <summary>Gets when the step was first due.</summary>
	internal required DateTime AvailableAt { get; init; }

	/// <summary>Gets or sets when the step can be claimed.</summary>
	internal required DateTime VisibleAt { get; set; }

	/// <summary>Gets or sets the token of the lease, or <see langword="null"/> when nobody holds the step.</summary>
	internal Guid? LockToken { get; set; }

	/// <summary>Gets or sets when the lease runs out.</summary>
	internal DateTime? LockedUntil { get; set; }

	/// <summary>Gets or sets whether a worker took the lease. A step held back after it was given up is leased to none.</summary>
	internal bool IsClaimed { get; set; }

	/// <summary>Gets or sets the number of claims.</summary>
	internal int DequeueCount { get; set; }
}
