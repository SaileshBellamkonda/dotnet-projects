// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Pages;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Adds the browser half of the shell's host.
/// </summary>
public static class UiShellWebAssemblyServiceCollectionExtensions
{
	/// <summary>
	/// Adds, in the browser project of a host that renders with WebAssembly, who is signed in, the sign-in actions and the
	/// API calls through the host.
	/// </summary>
	/// <param name="services">The services of the browser application.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Call it beside <c>AddUiShell</c>. It is <c>AddUiBrowserSignIn</c> of the component kit, which another shell can call
	/// itself. The server half is <c>AddUiShellServer</c> of <c>Ui.Shell.Server</c>.
	/// </para>
	/// <para>
	/// It also keeps the root component of the shell and its not-found and error pages in a trimmed publish.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddUiShell();
	/// builder.Services.AddUiShellWebAssembly();
	/// </code>
	/// </example>
	// The server names the root component in the page it renders, and the router finds the two pages by their routes.
	// Nothing in the browser refers to them, so a trimmed publish would leave them out.
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ShellRoutes))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ShellNotFoundPage))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ShellErrorPage))]
	public static IServiceCollection AddUiShellWebAssembly(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddUiBrowserSignIn();
	}
}
