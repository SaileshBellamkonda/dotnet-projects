// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Forwarding;
using GoldBull.Ui.Shell.Server.Headers;
using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// Maps the pipeline of the server half of a Blazor shell.
/// </summary>
public static class UiShellServerWebApplicationExtensions
{
	/// <summary>
	/// Adds the security headers, error pages, authentication, authorization and anti-forgery to the pipeline and maps the static assets, the
	/// pages under a root document, the sign-in endpoints and the API forwarder.
	/// </summary>
	/// <typeparam name="TDocument">The root component that renders the HTML document, such as <c>ShellDocument</c>.</typeparam>
	/// <param name="app">The host.</param>
	/// <returns>The builder of the mapped pages, for adding assemblies or conventions.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// <c>AddUiShellServer</c> was not called; or, in <c>Oidc</c> mode, more than one <see cref="UiDownstreamApi"/> is
	/// registered and one has neither scopes nor a resource.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The security headers of <see cref="UiSecurityHeadersOptions"/> are sent first in the pipeline, so that every
	/// response carries them, including HTTP Strict Transport Security: a host does not call <c>UseHsts</c> as well. The
	/// redirect of <c>UseHttpsRedirection</c> in front of the shell carries none.
	/// </para>
	/// <para>
	/// The pages of every registered <see cref="UiModule"/> are mapped with the render mode of <c>Ui:RenderMode</c>. An
	/// unknown address is answered by executing the request again at <c>/not-found</c>, and outside the Development
	/// environment a failed request at <c>/error</c>, so the document has to know both paths.
	/// </para>
	/// <para>
	/// Call it once, and do not map static assets or add the same middleware again. Behind a path base, call
	/// <c>UsePathBase</c> and then <c>UseRouting</c> before it.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// app.MapUiShellServer&lt;ShellDocument&gt;();
	/// </code>
	/// </example>
	public static RazorComponentsEndpointConventionBuilder MapUiShellServer<TDocument>(this WebApplication app)
		where TDocument : Microsoft.AspNetCore.Components.IComponent
	{
		ArgumentNullException.ThrowIfNull(app);

		UiShellServerSettings settings = app.Services.GetService<UiShellServerSettings>()
			?? throw new InvalidOperationException($"Call {nameof(UiShellServerHostApplicationBuilderExtensions.AddUiShellServer)} before {nameof(MapUiShellServer)}.");
		bool inBrowser = settings.RenderMode == UiRenderMode.WebAssembly;

		// Here, because only a built host knows every API that was registered.
		if (settings.AuthenticationMode == UiAuthenticationMode.Oidc)
		{
			UiOidcSignIn.VerifyApis(app.Services.GetServices<UiDownstreamApi>());
		}

		// First, so that the error pages, the status pages and the static assets carry the headers too. HSTS is sent here; do not also call UseHsts.
		app.UseMiddleware<UiSecurityHeadersMiddleware>();

		if (!app.Environment.IsDevelopment())
		{
			app.UseExceptionHandler("/error", createScopeForErrors: true);
		}
		else if (inBrowser)
		{
			app.UseWebAssemblyDebugging();
		}

		app.UseStatusCodePagesWithReExecute("/not-found", queryFormat: null, createScopeForStatusCodePages: true);
		app.UseAuthentication();
		app.UseAuthorization();
		app.UseAntiforgery();

		app.MapStaticAssets().AllowAnonymous();
		RazorComponentsEndpointConventionBuilder pages = app.MapRazorComponents<TDocument>();

		// Interactive server mode: the framework answers a page with frame-ancestors 'self' of its own, which would stand in for the policy of the security
		// headers, so it is left out when that policy is sent and carries frame-ancestors itself.
		bool ownPolicy = app.Services.GetRequiredService<IOptions<UiSecurityHeadersOptions>>().Value is { Enabled: true, ContentSecurityPolicy: { } policy }
			&& UiSecurityHeadersMiddleware.HasFrameAncestors(policy);

		if (inBrowser)
		{
			pages.AddInteractiveWebAssemblyRenderMode();
		}
		else
		{
			pages.AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = ownPolicy ? null : options.ContentSecurityFrameAncestorsPolicy);
		}

		IReadOnlyList<Assembly> modules = UiModuleAssemblies.GetAdditional(app.Services.GetServices<UiModule>(), typeof(TDocument).Assembly);

		if (modules.Count > 0)
		{
			pages.AddAdditionalAssemblies([.. modules]);
		}

		UiSignInEndpoints.Map(app);
		UiApiForwarder.Map(app);

		return pages;
	}
}
