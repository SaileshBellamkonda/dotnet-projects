// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>Keeps calendar feeds. It holds the hash of a feed token and never the token.</summary>
/// <remarks>Every member is safe to call from several processes at once.</remarks>
public interface IOpsRotaPlusCalendarFeedStore
{
	/// <summary>The length of a token hash, that of SHA-256.</summary>
	const int TokenHashLength = 32;

	/// <summary>Adds a feed, with the current actor as its creator.</summary>
	/// <param name="request">The new feed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns its identifier.</returns>
	/// <exception cref="ArgumentException">Thrown when the hash has another length or the subject is empty.</exception>
	Task<Guid> CreateAsync(CalendarFeedCreateRequest request, CancellationToken cancellationToken = default);

	/// <summary>Finds the feed of a token that is not revoked.</summary>
	/// <param name="tokenHash">The SHA-256 of the token.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the feed, or <see langword="null"/> for an unknown or revoked one.</returns>
	/// <exception cref="ArgumentException">Thrown when the hash has another length.</exception>
	Task<CalendarFeed?> FindByHashAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default);

	/// <summary>Gets a feed, also a revoked one.</summary>
	/// <param name="id">The <see cref="CalendarFeed.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the feed, or <see langword="null"/> when there is none.</returns>
	Task<CalendarFeed?> GetAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists feeds, revoked ones included, the newest first.</summary>
	/// <param name="createdBy">The creator to list, or <see langword="null"/> for all.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the feeds; empty when there is none.</returns>
	Task<IReadOnlyList<CalendarFeed>> ListAsync(string? createdBy = null, CancellationToken cancellationToken = default);

	/// <summary>Revokes a feed.</summary>
	/// <param name="id">The <see cref="CalendarFeed.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="false"/> when there is no feed to revoke.</returns>
	Task<bool> RevokeAsync(Guid id, CancellationToken cancellationToken = default);
}
