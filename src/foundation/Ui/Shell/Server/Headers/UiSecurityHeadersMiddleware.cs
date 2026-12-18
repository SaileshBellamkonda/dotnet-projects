// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.Headers;

/// <summary>
/// Adds the security headers of <see cref="UiSecurityHeadersOptions"/> to every response and hands the nonce of the request
/// to the rest of the pipeline.
/// </summary>
/// <remarks>
/// <para>
/// The nonce is 16 random bytes in Base64, new for every request, and stored in <c>HttpContext.Items</c> under
/// <see cref="UiSecurityHeadersOptions.NONCE_ITEM_KEY"/> for the shell document to put on its inline scripts. The headers are
/// set when the response starts, so that a header an endpoint or a later middleware set itself is kept.
/// </para>
/// </remarks>
internal sealed class UiSecurityHeadersMiddleware
{
	private const int NONCE_BYTES = 16;

	// The policy that the framework adds to an interactive server page unless it is suppressed.
	private const string FRAMEWORK_POLICY = "frame-ancestors 'self'";

	private readonly RequestDelegate _next;
	private readonly UiSecurityHeadersOptions _options;
	private readonly bool _development;
	private readonly string? _policyTemplate;

	/// <summary>
	/// Initializes the middleware.
	/// </summary>
	/// <param name="next">The next middleware.</param>
	/// <param name="options">The settings of the headers.</param>
	/// <param name="settings">The settings of the shell, for its render mode.</param>
	/// <param name="environment">The environment of the host.</param>
	public UiSecurityHeadersMiddleware(RequestDelegate next, IOptions<UiSecurityHeadersOptions> options, UiShellServerSettings settings, IHostEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(next);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(environment);

		_next = next;
		_options = options.Value;
		_development = environment.IsDevelopment();
		_policyTemplate = BuildPolicy(_options, settings.RenderMode == UiRenderMode.WebAssembly, IdentityProviderOrigin(settings));
	}

	/// <summary>
	/// Handles a request.
	/// </summary>
	/// <param name="context">The request.</param>
	/// <returns>A task that completes when the rest of the pipeline has.</returns>
	public Task InvokeAsync(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!_options.Enabled)
		{
			return _next(context);
		}

		string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(NONCE_BYTES));
		context.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY] = nonce;
		context.Response.OnStarting(static state =>
		{
			(UiSecurityHeadersMiddleware middleware, HttpContext http, string requestNonce) = ((UiSecurityHeadersMiddleware, HttpContext, string))state;
			middleware.Apply(http, requestNonce);

			return Task.CompletedTask;
		}, (this, context, nonce));

		return _next(context);
	}

	private static string? BuildPolicy(UiSecurityHeadersOptions options, bool inBrowser, string? identityProvider)
	{
		string? policy = options.ContentSecurityPolicy;

		if (string.IsNullOrEmpty(policy) || !string.Equals(policy, UiSecurityHeadersOptions.DEFAULT_CONTENT_SECURITY_POLICY, StringComparison.Ordinal))
		{
			return string.IsNullOrEmpty(policy) ? null : policy;
		}

		if (inBrowser)
		{
			policy = policy.Replace("script-src 'self' 'nonce-{nonce}'", "script-src 'self' 'nonce-{nonce}' 'wasm-unsafe-eval'", StringComparison.Ordinal);
		}

		return policy
			.Replace(UiSecurityHeadersOptions.STYLE_DIRECTIVE + ";", Extend(UiSecurityHeadersOptions.STYLE_DIRECTIVE, options.AdditionalStyleSources) + ";", StringComparison.Ordinal)
			.Replace(UiSecurityHeadersOptions.CONNECT_DIRECTIVE + ";", identityProvider is null ? UiSecurityHeadersOptions.CONNECT_DIRECTIVE + ";" : $"{UiSecurityHeadersOptions.CONNECT_DIRECTIVE} {identityProvider};", StringComparison.Ordinal)
			.Replace(UiSecurityHeadersOptions.FONT_DIRECTIVE + ";", Extend(UiSecurityHeadersOptions.FONT_DIRECTIVE, options.AdditionalFontSources) + ";", StringComparison.Ordinal);
	}

	private static string? IdentityProviderOrigin(UiShellServerSettings settings)
		=> settings.Oidc is { } oidc && Uri.TryCreate(oidc.Authority, UriKind.Absolute, out Uri? authority) ? authority.GetLeftPart(UriPartial.Authority) : null;

	private static string Extend(string directive, List<string> sources)
		=> sources.Count == 0 ? directive : $"{directive} {string.Join(' ', sources)}";

	private void Apply(HttpContext context, string nonce)
	{
		IHeaderDictionary headers = context.Response.Headers;

		Set(headers, "X-Content-Type-Options", _options.ContentTypeOptions);
		Set(headers, "Referrer-Policy", _options.ReferrerPolicy);
		Set(headers, "X-Frame-Options", _options.FrameOptions);
		string? policy = _policyTemplate?.Replace(UiSecurityHeadersOptions.NONCE_PLACEHOLDER, nonce, StringComparison.Ordinal);

		// A policy without frame-ancestors leaves the framework's header in place, which must not stand in for the policy.
		if (policy is not null && !HasFrameAncestors(policy) && headers.ContentSecurityPolicy == FRAMEWORK_POLICY)
		{
			headers.Append("Content-Security-Policy", policy);
		}
		else
		{
			Set(headers, "Content-Security-Policy", policy);
		}

		if (context.Request.IsHttps && !_development)
		{
			Set(headers, "Strict-Transport-Security", _options.StrictTransportSecurity);
		}
	}

	/// <summary>Reports whether a policy has a <c>frame-ancestors</c> directive of its own.</summary>
	/// <param name="policy">The policy.</param>
	/// <returns><see langword="true"/> when one of its directives is <c>frame-ancestors</c>.</returns>
	internal static bool HasFrameAncestors(string policy)
		=> policy.Split(';', StringSplitOptions.TrimEntries)
			.Any(static directive => directive.Split(' ', 2)[0].Equals("frame-ancestors", StringComparison.OrdinalIgnoreCase));

	private static void Set(IHeaderDictionary headers, string name, string? value)
	{
		if (!string.IsNullOrEmpty(value) && !headers.ContainsKey(name))
		{
			headers[name] = value;
		}
	}
}
