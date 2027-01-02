// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// Decides what a user may do. An implementation takes the place of the default rules, but it can only narrow what the
/// owner and share checks of the store allow, never grant more. An exception counts as a refusal.
/// </summary>
public interface IDashboardAuthorizer
{
	/// <summary>Says whether a user may take an action.</summary>
	/// <param name="principal">The user.</param>
	/// <param name="action">The action.</param>
	/// <param name="access">How the user stands to the dashboard, or <see langword="null"/> for <see cref="DashboardAction.Create"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to allow the action.</returns>
	ValueTask<bool> IsAllowedAsync(DashboardPrincipal principal, DashboardAction action, DashboardAccess? access, CancellationToken cancellationToken = default);
}
