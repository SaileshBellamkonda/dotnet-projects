// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Reads a list that a service splits into pages.</summary>
public interface IConnectionPager
{
	/// <summary>Reads the pages of a list, each with a <c>GET</c> request, within the limits of the request.</summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="stepName">The registered name of the step, a service key prefix included, or <see langword="null"/> when the caller has none.</param>
	/// <param name="request">What to read.</param>
	/// <param name="cancellationToken">A token that cancels the reading.</param>
	/// <returns>The items of all pages read.</returns>
	/// <exception cref="ConnectionException">
	/// Thrown when the step may not use the connection, a next page leads outside it, or a page has a non-success status, which
	/// <see cref="ConnectionException.StatusCode"/> then holds.
	/// </exception>
	ValueTask<PagedResult> ReadAllAsync(string connectionName, string? stepName, PagedRequest request, CancellationToken cancellationToken);
}
