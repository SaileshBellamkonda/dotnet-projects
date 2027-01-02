// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// What a storage provider implements. It checks in every operation that the user and roles given may do it, and
/// answers <see cref="DashboardStatus.NotFound"/> when they may not.
/// </summary>
public interface IDashboardStore
{
	/// <summary>Lists the dashboards the user owns or that are shared with the user.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the list.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(DashboardPrincipal principal, CancellationToken cancellationToken = default);

	/// <summary>Reads one dashboard.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the dashboard, or <see cref="DashboardStatus.NotFound"/>.</returns>
	Task<DashboardResult<StoredDashboard>> GetAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates a dashboard owned by the user.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="content">What to keep.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new dashboard.</returns>
	Task<DashboardResult<StoredDashboard>> CreateAsync(DashboardPrincipal principal, DashboardContent content, CancellationToken cancellationToken = default);

	/// <summary>Replaces a dashboard, if it is still at the expected version.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="expectedVersion">The version the change was made from.</param>
	/// <param name="content">What to keep.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the saved dashboard, or <see cref="DashboardStatus.Conflict"/> when nothing was written because it changed meanwhile.</returns>
	Task<DashboardResult<StoredDashboard>> UpdateAsync(DashboardPrincipal principal, Guid id, long expectedVersion, DashboardContent content, CancellationToken cancellationToken = default);

	/// <summary>Deletes a dashboard. Only its owner may.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> DeleteAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists the shares of a dashboard.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the shares.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default);

	/// <summary>Replaces the shares of a dashboard.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="shares">All shares it is to have.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> SetSharesAsync(DashboardPrincipal principal, Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default);

	/// <summary>Marks a dashboard as a favourite or default of the user.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="preference">The marks.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<DashboardResult> SetPreferenceAsync(DashboardPrincipal principal, Guid id, DashboardPreference preference, CancellationToken cancellationToken = default);

	/// <summary>Lists the kept earlier states of a dashboard, newest first.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the revisions.</returns>
	Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default);

	/// <summary>Reads one kept earlier state.</summary>
	/// <param name="principal">The user the operation is made for.</param>
	/// <param name="id">The dashboard.</param>
	/// <param name="version">The version of the revision.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the state, or <see cref="DashboardStatus.NotFound"/>.</returns>
	Task<DashboardResult<DashboardContent>> GetRevisionAsync(DashboardPrincipal principal, Guid id, long version, CancellationToken cancellationToken = default);
}
