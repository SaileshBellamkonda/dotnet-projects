// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Browser;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Ui;

/// <summary>
/// Adds the store of user preferences.
/// </summary>
/// <remarks>
/// <para>
/// A host that keeps preferences elsewhere, in its database for one, registers its own
/// <see cref="IUiPreferenceStore"/> as a scoped service, before or after this call.
/// </para>
/// </remarks>
public static class UiPreferencesServiceCollectionExtensions
{
	/// <summary>
	/// Adds the default <see cref="IUiPreferenceStore"/>, which keeps preferences in the local storage of the browser.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <c>AddUiModule</c> and <c>AddUiBrowserSignIn</c> call it. The store needs the script runtime that Blazor registers,
	/// and reads the request through <see cref="IUiRequestPreferences"/> when the host has one.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddUiPreferences(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddScoped<IUiPreferenceStore, UiBrowserPreferenceStore>();

		return services;
	}
}
