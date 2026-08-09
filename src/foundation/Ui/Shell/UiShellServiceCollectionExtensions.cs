// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;


namespace GoldBull.Ui.Shell;

/// <summary>
/// Registers the default shell.
/// </summary>
public static class UiShellServiceCollectionExtensions
{
	private const string USE_FONT_CDN_KEY = "Ui:UseFontCdn";

	/// <summary>
	/// Adds what the shell's layout needs: the Lumeo services, the store of user preferences, authorization
	/// for pages, the cascading authentication state and the options of the shell.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="configure">Sets the options of the shell, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Call it on the server and, when pages run in the browser, in the browser project too. Who the user is comes from
	/// elsewhere: the host registers an authentication state provider, and an <see cref="IUiSignInActions"/> if users can
	/// sign in and out. Modules are added with <c>AddUiModule</c>.
	/// </para>
	/// <para>
	/// The store of user preferences is the browser's, <c>AddUiPreferences</c> of the component kit. A host that keeps
	/// preferences elsewhere registers its own <see cref="IUiPreferenceStore"/>, before or after this call.
	/// </para>
	/// <para>
	/// A configured <c>Ui:RenderMode</c> (<c>Server</c> or <c>WebAssembly</c>) sets <see cref="UiShellOptions.RenderMode"/>,
	/// and a configured <c>Ui:UseFontCdn</c> (<c>true</c> or <c>false</c>) sets <see cref="UiShellOptions.UseFontCdn"/>;
	/// <paramref name="configure"/> runs afterwards and can replace them. A value that cannot be read throws an
	/// <see cref="InvalidOperationException"/> when the options are first used. Unless one of the two turns the font service
	/// on, the fonts come from the package of the shell.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddUiShell(this IServiceCollection services, Action<UiShellOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddLumeo();
		services.AddUiPreferences();
		services.AddAuthorizationCore();
		services.AddCascadingAuthenticationState();
		services.TryAddScoped<UiSessionState>();
		// For the pages that the server half writes itself, which link the icon of the document.
		services.TryAddSingleton<IUiDocumentIcon, ShellDocumentIcon>();

		OptionsBuilder<UiShellOptions> options = services.AddOptions<UiShellOptions>();

		// First, so that what the host sets in code wins over the configuration.
		options.Configure<IServiceProvider>(static (shell, provider) => ApplyConfiguration(shell, provider));

		if (configure is not null)
		{
			options.Configure(configure);
		}

		// After every other setting, so that the lists and the default are the ones the shell is going to use.
		options.PostConfigure(static shell => shell.Appearance.Validate());

		return services;
	}

	private static void ApplyConfiguration(UiShellOptions options, IServiceProvider provider)
	{
		if (provider.GetService<IConfiguration>() is not { } configuration)
		{
			return;
		}

		if (!string.IsNullOrWhiteSpace(configuration[UiRenderModeSetting.KEY]))
		{
			options.RenderMode = UiRenderModeSetting.Parse(configuration[UiRenderModeSetting.KEY]) == UiRenderMode.WebAssembly
				? RenderMode.InteractiveWebAssembly
				: RenderMode.InteractiveServer;
		}

		string? useFontCdn = configuration[USE_FONT_CDN_KEY];

		if (!string.IsNullOrWhiteSpace(useFontCdn))
		{
			options.UseFontCdn = bool.TryParse(useFontCdn, out bool use)
				? use
				: throw new InvalidOperationException($"{USE_FONT_CDN_KEY} is '{useFontCdn}'. Use true or false.");
		}
	}
}
