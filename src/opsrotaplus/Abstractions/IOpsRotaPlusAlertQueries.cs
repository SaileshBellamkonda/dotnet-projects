// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Reads alerts for people who look at them.
/// </summary>
public interface IOpsRotaPlusAlertQueries
{
	/// <summary>
	/// Lists alerts, the newest first, one page at a time.
	/// </summary>
	/// <param name="query">The filters and the page.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the page.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the page size is below 1 or above <see cref="AlertQuery.MaxPageSize"/>, or a filter holds an unknown value.</exception>
	/// <exception cref="ArgumentException">Thrown when the continuation token is not one a page returned.</exception>
	/// <remarks>
	/// Alerts are ordered by the time they opened, then by identifier. A walk through all pages returns no alert twice,
	/// and alerts that open during the walk are not returned.
	/// </remarks>
	Task<AlertPage> ListAsync(AlertQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets an alert with its history.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert and its history, or <see langword="null"/> when there is no alert.</returns>
	Task<AlertDetails?> GetDetailsAsync(Guid alertId, CancellationToken cancellationToken = default);
}
