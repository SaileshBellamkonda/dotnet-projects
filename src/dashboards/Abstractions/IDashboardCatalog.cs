// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// What the screens call. Every operation is made for the signed-in user, whom the implementation reads from the
/// sign-in, so no operation names a user. A dashboard the user may not see is answered as one that does not exist.
/// </summary>
public interface IDashboardCatalog
{
	/// <summary>Lists the dashboards the user owns or that are shared with the user.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the list.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(CancellationToken cancellationToken = default);

	/// <summary>Reads one dashboard.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the dashboard, or <see cref="DashboardStatus.NotFound"/>.</returns>
	Task<DashboardResult<Dashboard>> GetAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates a dashboard owned by the user.</summary>
	/// <param name="definition">The definition.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new dashboard.</returns>
	Task<DashboardResult<Dashboard>> CreateAsync(DashboardDefinition definition, CancellationToken cancellationToken = default);

	/// <summary>Replaces a dashboard, if it is still at the expected version.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="expectedVersion">The version the change was made from.</param>
	/// <param name="definition">The definition.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the saved dashboard, or <see cref="DashboardStatus.Conflict"/> when nothing was written because it changed meanwhile.</returns>
	Task<DashboardResult<Dashboard>> UpdateAsync(Guid id, long expectedVersion, DashboardDefinition definition, CancellationToken cancellationToken = default);

	/// <summary>Copies a dashboard the user may see into a new one the user owns, without shares.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="title">The title of the copy.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the copy.</returns>
	Task<DashboardResult<Dashboard>> CopyAsync(Guid id, string title, CancellationToken cancellationToken = default);

	/// <summary>Deletes a dashboard. Only its owner may.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists the shares of a dashboard.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the shares.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Replaces the shares of a dashboard.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="shares">All shares it is to have.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> SetSharesAsync(Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default);

	/// <summary>Marks a dashboard as a favourite or default of the user.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="preference">The marks.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> SetPreferenceAsync(Guid id, DashboardPreference preference, CancellationToken cancellationToken = default);

	/// <summary>Lists the kept earlier states of a dashboard, newest first.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the revisions.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Reads one kept earlier state.</summary>
	/// <param name="id">The dashboard.</param>
	/// <param name="version">The version of the revision.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the state, or <see cref="DashboardStatus.NotFound"/>.</returns>
	Task<DashboardResult<DashboardDefinition>> GetRevisionAsync(Guid id, long version, CancellationToken cancellationToken = default);
}
