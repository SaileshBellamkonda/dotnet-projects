// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>The search and read routes of the log API.</summary>
public interface ILogSearchApiClient
{
	/// <summary>Searches the entries of a time range.</summary>
	/// <param name="request">What to search for. For a next page, the same search with the cursor of the previous one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the response: the page; <c>400</c> for a search that is not valid or
	/// filters on what the caller may not read; <c>401</c> or <c>403</c> for a caller who may not search.
	/// </returns>
	[Post("/logmgmt/v1/logs/search")]
	Task<ApiResponse<LogPageResponse>> SearchAsync([Body] LogSearchRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reads one entry.</summary>
	/// <param name="id">The id of the entry.</param>
	/// <param name="timestamp">The timestamp of the entry, as a search returned it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the response: the entry, or <c>404</c> when there is none the caller may read.
	/// </returns>
	[Get("/logmgmt/v1/logs/{id}")]
	Task<ApiResponse<LogEntryResponse>> GetAsync(Guid id, [Query(Format = "O")] DateTimeOffset timestamp, CancellationToken cancellationToken = default);
}
