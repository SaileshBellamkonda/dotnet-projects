// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders a URL through the real Blazor router, so a test covers how a route's parameters are decoded rather than
/// assigning them to a page itself.
/// </summary>
internal static class BunitRouterExtensions
{
	private static readonly RenderFragment<RouteData> _found = static routeData => builder =>
	{
		builder.OpenComponent<RouteView>(0);
		builder.AddComponentParameter(1, nameof(RouteView.RouteData), routeData);
		builder.CloseComponent();
	};

	/// <summary>Navigates to <paramref name="href"/> and renders whatever page the registered modules route it to.</summary>
	/// <param name="context">The bUnit context to render in.</param>
	/// <param name="href">The URL, as a link would carry it.</param>
	/// <returns>The rendered router.</returns>
	public static IRenderedComponent<Router> RenderRoute(this BunitContext context, string href)
	{
		context.Services.GetRequiredService<NavigationManager>().NavigateTo(href);

		// The pages are routed by the assemblies the registered modules built, not by the project that holds them.
		Assembly application = typeof(BunitRouterExtensions).Assembly;

		return context.Render<Router>(parameters => parameters
			.Add(router => router.AppAssembly, application)
			.Add(router => router.AdditionalAssemblies, UiModuleAssemblies.GetAdditional(context.Services.GetServices<UiModule>(), application))
			.Add(router => router.Found, _found));
	}
}
