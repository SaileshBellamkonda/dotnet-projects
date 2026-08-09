// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Browser;

/// <summary>
/// Points the API clients of a browser at the host's forwarder, instead of at the APIs themselves.
/// </summary>
/// <param name="navigation">Where the application is served from.</param>
/// <remarks>Registered only by <c>AddUiBrowserSignIn</c>; its presence is what redirects the clients.</remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiForwarderAddresses(NavigationManager navigation)
{
	/// <summary>Gets the base address of the client of one API.</summary>
	/// <param name="api">The API.</param>
	/// <returns>An absolute address below the application base.</returns>
	public Uri GetBaseAddress(UiDownstreamApi api) => new(new Uri(navigation.BaseUri), UiHostEndpoints.GetForwarderPath(api.Name));
}
