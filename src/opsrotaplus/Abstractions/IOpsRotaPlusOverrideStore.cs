// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>Keeps the overrides of assignment groups and answers who is on call.</summary>
/// <remarks>
/// Times are UTC; a time without a kind is meant as UTC. An override is cancelled, never deleted. Every member is safe
/// to call from several processes at once.
/// </remarks>
public interface IOpsRotaPlusOverrideStore
{
	/// <summary>Adds an override.</summary>
	/// <param name="request">The new override.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns its identifier.</returns>
	/// <exception cref="ArgumentException">Thrown when a user or group identifier is empty, the new person is the replaced one, the range is empty or the reason is too long.</exception>
	/// <exception cref="OnCallOverrideConflictException">Thrown when the override overlaps another or would make a chain.</exception>
	Task<Guid> CreateAsync(OnCallOverrideCreateRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gets an override, also a cancelled one.</summary>
	/// <param name="id">The <see cref="OnCallOverride.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the override, or <see langword="null"/> when there is none.</returns>
	Task<OnCallOverride?> GetAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists the overrides that overlap a time range, the earliest first.</summary>
	/// <param name="rangeStart">The first instant of the range.</param>
	/// <param name="rangeEnd">The first instant after the range.</param>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/> to list, or <see langword="null"/> for all groups.</param>
	/// <param name="includeCancelled">Whether cancelled overrides are listed too.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the overrides; empty when there is none.</returns>
	Task<IReadOnlyList<OnCallOverride>> ListAsync(
		DateTime rangeStart,
		DateTime rangeEnd,
		Guid? assignmentGroupId = null,
		bool includeCancelled = false,
		CancellationToken cancellationToken = default);

	/// <summary>Cancels an override and records the current actor.</summary>
	/// <param name="id">The <see cref="OnCallOverride.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="false"/> when there is no override to cancel.</returns>
	Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Records that a notice about an override was sent; the first time is kept.</summary>
	/// <param name="id">The <see cref="OnCallOverride.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="false"/> when the override is unknown or already marked.</returns>
	Task<bool> MarkNotifiedAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Gets who is on call for a group at a time, with overrides applied.</summary>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="at">The instant.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user identifiers, ordered; empty when nobody is on call.</returns>
	Task<IReadOnlyList<Guid>> GetOnCallAsync(Guid assignmentGroupId, DateTime at, CancellationToken cancellationToken = default);
}
