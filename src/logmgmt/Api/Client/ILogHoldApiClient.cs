// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>The legal hold and partition routes of the log API. A host without retention answers them with <c>404</c>.</summary>
public interface ILogHoldApiClient
{
	/// <summary>Lists the holds of the applications the caller may read, newest first.</summary>
	/// <param name="includeReleased">Whether released holds are listed too.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response: the holds, or <c>401</c> or <c>403</c>.</returns>
	[Get("/logmgmt/v1/holds")]
	Task<ApiResponse<IReadOnlyList<LogHoldResponse>>> ListHoldsAsync(bool includeReleased = false, CancellationToken cancellationToken = default);

	/// <summary>Places a hold.</summary>
	/// <param name="request">The hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the response: the placed hold; <c>400</c> for a request that is not valid;
	/// <c>403</c> for a caller who may not hold that application, or all of them; <c>503</c> while retention holds its lock.
	/// </returns>
	[Post("/logmgmt/v1/holds")]
	Task<ApiResponse<LogHoldPlacementResponse>> PlaceHoldAsync([Body] LogHoldRequest request, CancellationToken cancellationToken = default);

	/// <summary>Releases a hold.</summary>
	/// <param name="id">The id of the hold.</param>
	/// <param name="request">Why the hold ends.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the response: <c>204</c>; <c>404</c> when there is no hold the caller may
	/// see; <c>409</c> when it is released already.
	/// </returns>
	[Post("/logmgmt/v1/holds/{id}/release")]
	Task<IApiResponse> ReleaseHoldAsync(Guid id, [Body] LogHoldReleaseRequest request, CancellationToken cancellationToken = default);

	/// <summary>Lists the monthly partitions, oldest first.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response: the partitions, or <c>401</c> or <c>403</c>.</returns>
	[Get("/logmgmt/v1/partitions")]
	Task<ApiResponse<IReadOnlyList<LogPartitionResponse>>> ListPartitionsAsync(CancellationToken cancellationToken = default);
}
