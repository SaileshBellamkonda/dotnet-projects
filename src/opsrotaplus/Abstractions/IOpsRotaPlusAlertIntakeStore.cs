// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Finds and updates the alerts that deliveries of a monitoring system report.
/// </summary>
/// <remarks>
/// No member opens an alert; <see cref="IOpsRotaPlusAlertStore.CreateOrGetAsync"/> does. A failure of the store is an
/// exception, never a <see langword="null"/> or <see langword="false"/> answer.
/// </remarks>
public interface IOpsRotaPlusAlertIntakeStore
{
	/// <summary>
	/// Gets the unresolved alert of a dedup key.
	/// </summary>
	/// <param name="dedupKey">The <see cref="Alert.DedupKey"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert, or <see langword="null"/> when the key has no unresolved alert.</returns>
	/// <exception cref="ArgumentException">Thrown when the dedup key is empty or longer than the store accepts.</exception>
	/// <remarks>This member creates nothing.</remarks>
	Task<Alert?> FindOpenAsync(string dedupKey, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the alert of a dedup key that was resolved last.
	/// </summary>
	/// <param name="dedupKey">The <see cref="Alert.DedupKey"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert, or <see langword="null"/> when no alert of the key was resolved.</returns>
	/// <exception cref="ArgumentException">Thrown when the dedup key is empty or longer than the store accepts.</exception>
	Task<Alert?> FindLastResolvedAsync(string dedupKey, CancellationToken cancellationToken = default);

	/// <summary>
	/// Replaces the data of an unresolved alert, if it still holds the data the caller read.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="expectedData">The data the caller read. Change a copy of <see cref="Alert.Data"/>, not the value itself.</param>
	/// <param name="data">The new data.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert holds the new data, or <see langword="false"/> when it is unknown or resolved or holds other data.</returns>
	/// <remarks>
	/// This is a compare and set, so of two deliveries that read the same data only one writes, and the other reads again.
	/// Data is compared as JSON values, so the order of members does not matter. A repeated call answers
	/// <see langword="true"/> while the alert still holds the new data.
	/// </remarks>
	Task<bool> UpdateDataAsync(Guid alertId, JsonNode expectedData, JsonNode data, CancellationToken cancellationToken = default);
}
