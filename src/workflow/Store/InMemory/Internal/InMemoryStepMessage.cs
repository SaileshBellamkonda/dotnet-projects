// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A scheduled step and its lease.
/// </summary>
internal sealed class InMemoryStepMessage
{
	/// <summary>The <see cref="VisibleAt"/> of a step that is not admitted, which no claim reaches.</summary>
	internal static readonly DateTime WAITING = DateTime.MaxValue;

	/// <summary>
	/// The <see cref="FairTag"/> of a step that is not due: it has no place in weighted order yet, and competes after every
	/// step of its level that has one.
	/// </summary>
	internal const long UNPLACED = long.MaxValue;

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

	/// <summary>Gets the named limit of the step, or <see langword="null"/>.</summary>
	internal string? LimitName { get; init; }

	/// <summary>Gets the key the limit counts the step by, or <see langword="null"/>.</summary>
	internal string? LimitKey { get; init; }

	/// <summary>Gets the level the step is claimed and admitted at.</summary>
	internal required WorkflowStepPriority Priority { get; init; }

	/// <summary>Gets the fairness key of the step; the empty string when it has none.</summary>
	internal required string FairnessKey { get; init; }

	/// <summary>Gets when the step was scheduled.</summary>
	internal required DateTime QueuedAt { get; init; }

	/// <summary>Gets a value indicating whether the step waits to be admitted.</summary>
	internal bool IsWaiting => VisibleAt == WAITING;

	/// <summary>Gets when the step was first due.</summary>
	internal required DateTime AvailableAt { get; init; }

	/// <summary>Gets or sets when the step can be claimed, or <see cref="WAITING"/>.</summary>
	internal required DateTime VisibleAt { get; set; }

	/// <summary>Gets or sets when the rate of its limit lets the step start, or <see langword="null"/> without a token of it.</summary>
	internal DateTime? RateStartAt { get; set; }

	/// <summary>Gets or sets what the token of <see cref="RateStartAt"/> cost the rate, to give it back.</summary>
	internal TimeSpan RateInterval { get; set; }

	/// <summary>
	/// Gets or sets the place of the step in weighted order: <see cref="UNPLACED"/> while it is not due, and
	/// <see langword="null"/> while it has not been tagged.
	/// </summary>
	internal long? FairTag { get; set; }

	/// <summary>
	/// Gets or sets the tag the step last competed with for its limit after it fell behind, or <see langword="null"/>. It
	/// is kept apart from <see cref="FairTag"/>, which orders the steps of its own key.
	/// </summary>
	internal long? AdmissionTag { get; set; }

	/// <summary>Gets or sets whether the step has entered the ready set of weighted order.</summary>
	internal bool IsFairReady { get; set; }

	/// <summary>Gets or sets the token of the lease, or <see langword="null"/> when nobody holds the step.</summary>
	internal Guid? LockToken { get; set; }

	/// <summary>Gets or sets when the lease runs out.</summary>
	internal DateTime? LockedUntil { get; set; }

	/// <summary>Gets or sets whether a worker took the lease. A step held back after it was given up is leased to none.</summary>
	internal bool IsClaimed { get; set; }

	/// <summary>Gets or sets the number of claims.</summary>
	internal int DequeueCount { get; set; }
}
