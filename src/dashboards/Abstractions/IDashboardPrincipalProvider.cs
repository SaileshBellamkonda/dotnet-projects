// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>Says who is signed in. A server implements it over its sign-in; it never reads what a caller sends.</summary>
public interface IDashboardPrincipalProvider
{
	/// <summary>Gets the signed-in user.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the user, or <see langword="null"/> when nobody is signed in.</returns>
	ValueTask<DashboardPrincipal?> GetPrincipalAsync(CancellationToken cancellationToken = default);
}
