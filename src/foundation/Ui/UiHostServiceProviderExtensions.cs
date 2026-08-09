// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Lumeo.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Checks that a host has registered what UI modules expect from it.
/// </summary>
/// <remarks>
/// <para>
/// A module can be hosted by any shell, so what a shell forgets would otherwise show only on the first page that needs
/// it.
/// </para>
/// </remarks>
public static class UiHostServiceProviderExtensions
{
	private const string KIT_STYLE_SHEET = "_content/GoldBull.Ui/ui.css";

	/// <summary>
	/// Throws when a service that UI modules need is not registered.
	/// </summary>
	/// <param name="services">The services of the built host.</param>
	/// <param name="hostAssembly">The assembly of the host's own pages, or <see langword="null"/> when it has none to compare.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// A needed service is missing, or two pages answer one route; the message names every missing service and every
	/// pair of pages, and after the services what a host needs that the check cannot see.
	/// </exception>
	/// <remarks>
	/// <para>
	/// It checks for an authentication state provider, for the Lumeo services and, when a downstream API is registered,
	/// for an <see cref="IApiCredentialProvider"/>. Nothing is created by the check.
	/// </para>
	/// <para>
	/// It also compares the routes of the pages: the public components with a <c>[Route]</c> in the assemblies of the
	/// registered modules, and in <paramref name="hostAssembly"/> when a host passes its own, to include its pages. Two pages
	/// whose templates are equal once case, the names and constraints of parameters and the slashes at both ends are left
	/// out (<c>/orders/{id}</c> and <c>/Orders/{Id:int}</c>) would make the router fail to build its routes, so the check
	/// names both pages and the route. A catch-all parameter (<c>{*path}</c>) is not a single segment (<c>{path}</c>). An
	/// assembly that two modules list is read once.
	/// </para>
	/// <para>
	/// What a layout supplies cannot be seen from the services and stays the host's job: the cascading authentication
	/// state; Lumeo's <c>OverlayProvider</c> and <c>ToastProvider</c>, without which no dialog and no toast appears; the
	/// style sheets and scripts, those of Lumeo and of the registered modules among them; static files served with
	/// <c>MapStaticAssets</c>, which gives the vendored script modules their content type; and the router's additional
	/// assemblies (see <see cref="UiModuleAssemblies"/>). A host that passes the check can still lack any of these.
	/// </para>
	/// </remarks>
	public static void VerifyUiHost(this IServiceProvider services, Assembly? hostAssembly = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		IServiceProviderIsService registrations = services.GetRequiredService<IServiceProviderIsService>();
		List<string> missing = [];

		if (!registrations.IsService(typeof(AuthenticationStateProvider)))
		{
			missing.Add($"{nameof(AuthenticationStateProvider)}: register the authentication state of the host.");
		}

		if (!registrations.IsService(typeof(IOverlayService))
			|| !registrations.IsService(typeof(IToastService))
			|| !registrations.IsService(typeof(IThemeService)))
		{
			missing.Add("Lumeo services: call AddLumeo().");
		}

		if (services.GetServices<UiDownstreamApi>().Any() && !registrations.IsService(typeof(IApiCredentialProvider)))
		{
			missing.Add($"{nameof(IApiCredentialProvider)}: register the credential for calls to the downstream APIs.");
		}

		List<string> duplicates = DuplicateRoutes(services, hostAssembly);

		if (missing.Count > 0 || duplicates.Count > 0)
		{
			string missingText = missing.Count > 0 ? $" Missing: {string.Join(" ", missing)} {DescribeUnchecked(services)}" : string.Empty;
			string duplicateText = duplicates.Count > 0
				? $" Two pages answer one route, and the router cannot be built with that: {string.Join(" ", duplicates)}"
				: string.Empty;

			throw new InvalidOperationException($"This host cannot show UI modules yet.{missingText}{duplicateText}");
		}
	}

	// The pages of the modules and of the host, grouped by the route they answer; a group of two types is a collision. A trimmed
	// host keeps the pages its router needs and the check reads what is left: a page that was removed cannot collide.
	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reads the types that are there; a type the trimmer removed answers no route.")]
	private static List<string> DuplicateRoutes(IServiceProvider services, Assembly? hostAssembly)
	{
		IEnumerable<Assembly> assemblies = services.GetServices<UiModule>().Select(static module => module.Assembly);

		if (hostAssembly is not null)
		{
			assemblies = assemblies.Append(hostAssembly);
		}

		return
		[
			.. assemblies
				.Distinct()
				.SelectMany(static assembly => assembly.ExportedTypes)
				.Where(static type => typeof(Microsoft.AspNetCore.Components.IComponent).IsAssignableFrom(type))
				.SelectMany(static type => type.GetCustomAttributes<RouteAttribute>(inherit: false)
					.Select(route => (Route: UiRouteTemplates.Normalize(route.Template), Type: type)))
				.GroupBy(static page => page.Route, StringComparer.Ordinal)
				.Select(static group => (group.Key, Types: group.Select(static page => page.Type).Distinct().Select(static type => type.FullName ?? type.Name).Order(StringComparer.Ordinal).ToArray()))
				.Where(static group => group.Types.Length > 1)
				.OrderBy(static group => group.Key, StringComparer.Ordinal)
				.Select(static group => $"{string.Join(" and ", group.Types)} both answer '{group.Key}'.")
		];
	}

	// Said with a failure, so that a host being put together learns of these here rather than page by page.
	private static string DescribeUnchecked(IServiceProvider services)
	{
		IEnumerable<string> styleSheets = services.GetServices<UiModule>()
			.SelectMany(static module => module.StyleSheets)
			.Prepend(KIT_STYLE_SHEET)
			.Distinct(StringComparer.Ordinal);

		return "Needed too, though this check cannot see them: the authentication state cascaded to the pages; the Lumeo "
			+ "OverlayProvider and ToastProvider in the layout; in the document the style sheets and script of Lumeo "
			+ "(_content/Lumeo/css/lumeo.css, _content/Lumeo/css/lumeo-utilities.css, _content/Lumeo/js/theme.js) and "
			+ $"{string.Join(", ", styleSheets)}; static files served with MapStaticAssets; and the assemblies of the modules "
			+ $"for the router ({nameof(UiModuleAssemblies)}).";
	}
}
