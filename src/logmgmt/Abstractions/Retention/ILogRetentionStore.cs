// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>Manages legal holds and reports the monthly partitions of the stored logs.</summary>
/// <remarks>The store does no authorization. It removes no data, and a hold is never deleted.</remarks>
public interface ILogRetentionStore
{
	/// <summary>Places a hold.</summary>
	/// <param name="applicationId">The application the hold is for, or <see langword="null"/> for all.</param>
	/// <param name="heldFrom">The start of the held range, inclusive.</param>
	/// <param name="heldTo">The end of the held range, exclusive.</param>
	/// <param name="reason">Why the data is held, 1 to 1000 characters.</param>
	/// <param name="actor">Who places the hold, 1 to 255 characters.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the hold with the months it can no longer or not yet cover.</returns>
	/// <exception cref="ArgumentException">Thrown when a text is empty or too long or the application id is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="heldTo"/> is not after <paramref name="heldFrom"/>.</exception>
	/// <exception cref="TimeoutException">Thrown when retention did not release its lock in time; no hold is placed.</exception>
	Task<LogHoldPlacement> PlaceHoldAsync(
		Guid? applicationId,
		DateTimeOffset heldFrom,
		DateTimeOffset heldTo,
		string reason,
		string actor,
		CancellationToken cancellationToken = default);

	/// <summary>Releases a hold.</summary>
	/// <param name="id">The id of the hold.</param>
	/// <param name="reason">Why the hold ends, 1 to 1000 characters.</param>
	/// <param name="actor">Who releases the hold, 1 to 255 characters.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="false"/> when there is no unreleased hold of that id.</returns>
	/// <exception cref="ArgumentException">Thrown when a text is empty or too long.</exception>
	Task<bool> ReleaseHoldAsync(Guid id, string reason, string actor, CancellationToken cancellationToken = default);

	/// <summary>Reads one hold, released or not.</summary>
	/// <param name="id">The id of the hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the hold, or <see langword="null"/> when there is none.</returns>
	Task<LogLegalHold?> GetHoldAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists holds, newest first.</summary>
	/// <param name="includeReleased">Whether released holds are listed too.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the holds.</returns>
	Task<IReadOnlyList<LogLegalHold>> ListHoldsAsync(bool includeReleased = false, CancellationToken cancellationToken = default);

	/// <summary>Lists the monthly partitions, oldest first, detached ones included.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the partitions.</returns>
	Task<IReadOnlyList<LogPartitionStatus>> ListPartitionsAsync(CancellationToken cancellationToken = default);

	/// <summary>Lists what retention did with the partitions, oldest first.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the history.</returns>
	Task<IReadOnlyList<LogPartitionHistoryEntry>> ListHistoryAsync(CancellationToken cancellationToken = default);
}
