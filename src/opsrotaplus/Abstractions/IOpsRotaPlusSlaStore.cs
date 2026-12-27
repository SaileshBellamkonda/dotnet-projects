// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Keeps the SLA targets of assignment groups.
/// </summary>
/// <remarks>
/// A group has at most one active target for a severity. Every member is safe to call from several processes at once.
/// </remarks>
public interface IOpsRotaPlusSlaStore
{
	/// <summary>
	/// Lists SLA targets, inactive ones included.
	/// </summary>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/> to list, or <see langword="null"/> for all groups.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the targets; empty when there is none.</returns>
	Task<IReadOnlyList<SlaTarget>> ListAsync(Guid? assignmentGroupId = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets an SLA target.
	/// </summary>
	/// <param name="id">The <see cref="SlaTarget.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the target, or <see langword="null"/> when there is none.</returns>
	Task<SlaTarget?> GetAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the active target of a group for a severity.
	/// </summary>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="severity">The severity.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the target, or <see langword="null"/> when there is none.</returns>
	Task<SlaTarget?> FindActiveAsync(Guid assignmentGroupId, AlertSeverity severity, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates an SLA target.
	/// </summary>
	/// <param name="request">The new target.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns its identifier.</returns>
	/// <exception cref="ArgumentException">Thrown when a value is out of its range.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the group already has an active target for the severity.</exception>
	Task<Guid> CreateAsync(SlaTargetCreateRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Changes an SLA target.
	/// </summary>
	/// <param name="request">The change.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the target exists, or <see langword="false"/> when it does not.</returns>
	/// <exception cref="ArgumentException">Thrown when a value is out of its range.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the group already has an active target for the severity.</exception>
	Task<bool> UpdateAsync(SlaTargetUpdateRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an SLA target.
	/// </summary>
	/// <param name="id">The <see cref="SlaTarget.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when a target was deleted, or <see langword="false"/> when there was none.</returns>
	Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
