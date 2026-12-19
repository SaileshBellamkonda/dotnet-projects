// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Forwarding;
using GoldBull.Ui.Shell.Server.Headers;
using GoldBull.Ui.Shell.Server.Proxy;
using GoldBull.Ui.Shell.Server.SignIn;
using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// Adds the server half of a Blazor shell: sign-in, token refresh and the forwarding of the browser's API calls.
/// </summary>
/// <remarks>
/// <para>
/// It depends on <c>Ui.Abstractions</c> only, so any shell can use it. The pipeline is mapped by
/// <see cref="UiShellServerWebApplicationExtensions.MapUiShellServer{TDocument}"/>.
/// </para>
/// </remarks>
public static class UiShellServerHostApplicationBuilderExtensions
{
	/// <summary>
	/// Adds Razor components in the configured render mode, authentication and authorization, the credential for calls to
	/// the registered APIs and the forwarder of the browser's calls.
	/// </summary>
	/// <param name="builder">The builder of the host.</param>
	/// <param name="configurationSectionPath">The configuration section of the sign-in.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configurationSectionPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionPath"/> is empty or white space.</exception>
	/// <exception cref="InvalidOperationException">
	/// The method was already called; <c>Mode</c> is missing or unknown; <c>Mode</c> is <c>Development</c> outside the
	/// Development environment; the identity provider or the client is not configured; or <c>Ui:RenderMode</c> is unknown.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The section holds <c>Mode</c>, which is required: <c>Oidc</c> signs users in with OpenID Connect (the authorization
	/// code flow with PKCE and a refresh token), and <c>Development</c> signs every request in as one fixed user without
	/// any token and works only in the Development environment. <c>Oidc</c> mode reads <c>Oidc:Authority</c> and
	/// <c>Oidc:ClientId</c> (required), <c>Oidc:ClientSecret</c>, <c>Oidc:Scope</c> (default <c>openid profile</c>;
	/// <c>offline_access</c> and the scopes of the registered APIs are added), <c>Oidc:NameClaimType</c> (default
	/// <c>name</c>) and <c>Oidc:RoleClaimType</c> (default <c>role</c>). Claim names are not translated.
	/// </para>
	/// <para>
	/// The render mode comes from <c>Ui:RenderMode</c>, <c>Server</c> (the default) or <c>WebAssembly</c>. A shell reads the
	/// same value.
	/// </para>
	/// <para>
	/// The tokens are kept in the memory of the server, so that one node serves a user; after a restart users sign in
	/// again. APIs are registered with <c>AddUiApiClient</c> or as a <see cref="UiDownstreamApi"/> service. A host replaces
	/// <see cref="IApiCredentialProvider"/>, <see cref="IUiSignInActions"/> or <see cref="IUiRequestPreferences"/> by
	/// registering its own.
	/// </para>
	/// <para>
	/// With more than one API in <c>Oidc</c> mode, each needs <see cref="UiDownstreamApi.Scopes"/> or a
	/// <see cref="UiDownstreamApi.Resource"/>, so that none gets a token meant for another as well;
	/// <see cref="UiShellServerWebApplicationExtensions.MapUiShellServer{TDocument}"/> stops the host otherwise.
	/// </para>
	/// <para>
	/// Behind a reverse proxy the host applies the forwarded for, protocol, host and prefix headers of the proxies that
	/// <c>Ui:Proxy</c> trusts (see <see cref="UiProxyOptions"/>), and of nobody else, ahead of the rest of the pipeline.
	/// A proxy on the same machine is trusted by default; any other has to be configured, and a value that cannot be read
	/// stops the host.
	/// </para>
	/// <para>
	/// The sign-ins live in the memory of the process; <see cref="UiShellServerSessionExtensions.AddUiShellServerDistributedSessions"/>
	/// keeps them in a distributed cache, so that a restart or a second node does not sign users out.
	/// </para>
	/// <para>
	/// The forwarder passes on only the request headers an API call needs; a host that relies on another one adds it to
	/// <see cref="UiShellServerOptions.ForwarderAdditionalRequestHeaders"/>.
	/// </para>
	/// <para>
	/// In <c>Oidc</c> mode a sign-in ends by signing out (also through the host's own <c>SignOutAsync</c> of the cookie
	/// scheme, or the identity provider's front-channel sign-out at <c>/signout-oidc</c>), by the identity provider ending
	/// the grant, by a new sign-in of the same browser, after
	/// <see cref="UiShellServerOptions.SessionIdleTimeout"/> without use, or after
	/// <see cref="UiShellServerOptions.SessionMaximumLifetime"/>. Then its refresh token is revoked, forwarded calls that
	/// are still open are cut off and its circuits turn anonymous. A stream that an application opens itself, from a
	/// circuit straight to an API, is the application's to close when the authentication state changes.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.AddUiShellServer("Authentication");
	/// </code>
	/// </example>
	public static IHostApplicationBuilder AddUiShellServer(this IHostApplicationBuilder builder, string configurationSectionPath = "Authentication")
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionPath);

		IServiceCollection services = builder.Services;

		if (services.Any(static descriptor => descriptor.ServiceType == typeof(UiShellServerSettings)))
		{
			throw new InvalidOperationException($"{nameof(AddUiShellServer)} can be called once.");
		}

		UiShellServerSettings settings = UiShellServerSettings.Read(builder.Configuration, configurationSectionPath);

		if (settings.AuthenticationMode == UiAuthenticationMode.Development && !builder.Environment.IsDevelopment())
		{
			throw new InvalidOperationException(
				$"{configurationSectionPath}:Mode '{nameof(UiAuthenticationMode.Development)}' signs everybody in and is allowed in the Development environment only; this is '{builder.Environment.EnvironmentName}'.");
		}

		services.AddSingleton(settings);
		services.AddOptions<UiShellServerOptions>()
			.Validate(
				static options => options.SessionIdleTimeout > TimeSpan.Zero && options.SessionMaximumLifetime > TimeSpan.Zero
					&& options.SessionRevalidationInterval > TimeSpan.Zero && options.ForwarderActivityTimeout > TimeSpan.Zero
					&& options.TokenRequestTimeout > TimeSpan.Zero,
				$"The durations of {nameof(UiShellServerOptions)} must be positive.")
			.Validate(
				static options => !options.ForwarderAdditionalRequestHeaders.Any(UiForwarderTransformer.IsNeverForwarded),
				$"{nameof(UiShellServerOptions)}.{nameof(UiShellServerOptions.ForwarderAdditionalRequestHeaders)} names a header that is never forwarded: Cookie, Authorization, Proxy-Authorization, X-API-Key, Forwarded, Host, {UiHostEndpoints.ANTI_FORGERY_HEADER_NAME}, or one that starts with X-Forwarded- or X-Original-.")
			.ValidateOnStart();
		services.AddOptions<UiSecurityHeadersOptions>()
			.BindConfiguration(UiSecurityHeadersOptions.SECTION)
			.ValidateOnStart();
		services.AddSingleton<IValidateOptions<UiSecurityHeadersOptions>, UiSecurityHeadersOptionsValidator>();
		services.TryAddSingleton(TimeProvider.System);

		IRazorComponentsBuilder components = services.AddRazorComponents();

		if (settings.RenderMode == UiRenderMode.WebAssembly)
		{
			components.AddInteractiveWebAssemblyComponents().AddAuthenticationStateSerialization();
		}
		else
		{
			components.AddInteractiveServerComponents();
		}

		// Secure when the request is HTTPS, which behind a TLS-terminating proxy it is once the forwarded scheme is applied; the
		// framework's own default is not to mark the cookie at all.
		services.AddAntiforgery(static options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
		// The framework writes X-Frame-Options: SAMEORIGIN whenever it makes a token, ahead of the security headers, which never
		// overwrite a header of the response; with those headers on, the one of UiSecurityHeadersOptions is the only one.
		services.AddOptions<AntiforgeryOptions>().Configure<IOptions<UiSecurityHeadersOptions>>(
			static (antiforgery, headers) => antiforgery.SuppressXFrameOptionsHeader = headers.Value.Enabled && !string.IsNullOrEmpty(headers.Value.FrameOptions));
		services.AddAuthorization();
		services.AddCascadingAuthenticationState();
		services.AddHttpContextAccessor();
		// After the Razor components, so that this replaces their provider.
		services.AddScoped<AuthenticationStateProvider, UiRevalidatingAuthenticationStateProvider>();
		services.AddSingleton<UiUserSessionStore>();
		services.TryAddScoped<IUiRequestPreferences, UiCookieRequestPreferences>();
		services.TryAddScoped<IUiRequestNonce, UiRequestNonce>();
		services.TryAddScoped<IUiSignInActions, UiServerSignInActions>();

		services.AddHttpClient();
		services.AddHttpForwarder();
		services.AddSingleton<UiForwarderInvoker>();

		if (settings.Oidc is { } oidc)
		{
			UiOidcSignIn.Add(services, oidc);
		}
		else
		{
			services
				.AddAuthentication(UiDevelopmentAuthenticationHandler.SCHEME_NAME)
				.AddScheme<AuthenticationSchemeOptions, UiDevelopmentAuthenticationHandler>(UiDevelopmentAuthenticationHandler.SCHEME_NAME, static _ => { });
			services.TryAddScoped<IApiCredentialProvider, UiDevelopmentApiCredentialProvider>();
		}

		// Before the host's own middleware, so that the forwarded scheme, host and prefix are in place for the HTTPS redirection and routing.
		services.AddSingleton<IStartupFilter>(new UiProxyStartupFilter(settings.Proxy));

		return builder;
	}
}
