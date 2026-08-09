// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Browser;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Ui;

/// <summary>
/// Adds the browser half of the sign-in of a host that signs users in on the server.
/// </summary>
/// <remarks>
/// <para>
/// For the browser (WebAssembly) project of such a host. It is part of the component kit rather than of a shell, so that
/// any shell can use it. The server half is <c>Ui.Shell.Server</c> or a host's own endpoints with the same paths, see
/// <see cref="UiHostEndpoints"/>.
/// </para>
/// </remarks>
public static class UiBrowserSignInServiceCollectionExtensions
{
	/// <summary>
	/// Adds who is signed in, as the server wrote it into the page, the sign-in and sign-out actions, and the way API calls
	/// go through the host's forwarder.
	/// </summary>
	/// <param name="services">The services of the browser application.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The clients added with <c>AddUiApiClient</c>, before or after this call, then call
	/// <c>/_api/{name}/</c> of the host with the anti-forgery header, whatever base address they were described with. The
	/// user's name and roles come from the server; the browser holds no token. A host replaces
	/// <see cref="IApiCredentialProvider"/> or <see cref="IUiSignInActions"/> by registering its own.
	/// </para>
	/// <para>
	/// It also adds the default store of user preferences (see
	/// <see cref="UiPreferencesServiceCollectionExtensions.AddUiPreferences"/>), which a store of the host replaces.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddUiBrowserSignIn(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddAuthorizationCore();
		services.AddCascadingAuthenticationState();
		services.AddAuthenticationStateDeserialization();
		services.TryAddScoped<UiSessionState>();
		services.TryAddScoped<UiForwarderAddresses>();
		services.TryAddScoped<IApiCredentialProvider, UiForwarderCredentialProvider>();
		services.TryAddScoped<IUiSignInActions, UiBrowserSignInActions>();
		services.AddUiPreferences();

		return services;
	}
}
