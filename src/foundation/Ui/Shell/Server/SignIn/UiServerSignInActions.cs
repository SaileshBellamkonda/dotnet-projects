// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// Signs in and out through the server's endpoints with a full page load.
/// </summary>
/// <param name="navigation">The navigation of the circuit or of the request.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiServerSignInActions(NavigationManager navigation) : IUiSignInActions
{
	/// <inheritdoc/>
	public Task SignInAsync(string? returnUrl, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		string address = LocalReturnUrl.Normalize(returnUrl, new Uri(navigation.BaseUri).AbsolutePath);

		navigation.NavigateTo($"{UiHostEndpoints.SIGN_IN_PATH}?{UiHostEndpoints.RETURN_URL_PARAMETER}={Uri.EscapeDataString(address)}", forceLoad: true);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task SignOutAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// The page it leads to asks to confirm, and posts the anti-forgery token that signing out needs.
		navigation.NavigateTo(UiHostEndpoints.SIGN_OUT_PATH, forceLoad: true);
		return Task.CompletedTask;
	}
}
