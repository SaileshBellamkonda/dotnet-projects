// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Headers;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The security headers: which are sent, when, and that the nonce of the policy is new for every request.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiSecurityHeadersTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryResponse_CarriesTheDefaultHeaders()
	{
		await using WebApplication app = await StartAsync(Environments.Production).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
		Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"].ToString());
		Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());
		Assert.Contains("script-src 'self' 'nonce-", context.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheNonce_DiffersPerRequestAndMatchesTheItemOfTheRequest()
	{
		await using WebApplication app = await StartAsync(Environments.Production).ConfigureAwait(true);

		HttpContext first = await SendAsync(app, https: false).ConfigureAwait(true);
		HttpContext second = await SendAsync(app, https: false).ConfigureAwait(true);

		string firstNonce = (string)first.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY]!;
		string secondNonce = (string)second.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY]!;
		Assert.NotEqual(firstNonce, secondNonce);
		Assert.Equal(16, Convert.FromBase64String(firstNonce).Length);
		Assert.Contains($"'nonce-{firstNonce}'", first.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
		Assert.Contains($"'nonce-{secondNonce}'", second.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("{nonce}", first.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Production", false, false)]
	[InlineData("Development", true, false)]
	[InlineData("Production", true, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StrictTransportSecurity_IsSentOnlyOverHttpsOutsideDevelopment(string environment, bool https, bool expected)
	{
		await using WebApplication app = await StartAsync(environment).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https).ConfigureAwait(true);

		Assert.Equal(expected, context.Response.Headers.ContainsKey("Strict-Transport-Security"));

		if (expected)
		{
			Assert.Equal("max-age=31536000", context.Response.Headers["Strict-Transport-Security"].ToString());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHeaderTheEndpointSetItself_IsKept()
	{
		await using WebApplication app = await StartCoreAsync(
			Environments.Production,
			endpoint: static context =>
			{
				context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
				context.Response.Headers["Content-Security-Policy"] = "default-src 'none'";

				return Task.CompletedTask;
			}).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: true).ConfigureAwait(true);

		Assert.Equal("SAMEORIGIN", context.Response.Headers["X-Frame-Options"].ToString());
		Assert.Equal("default-src 'none'", context.Response.Headers["Content-Security-Policy"].ToString());
		Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenDisabled_NoHeaderIsSentAndNoNonceIsMade()
	{
		await using WebApplication app = await StartAsync(Environments.Production, ("Ui:SecurityHeaders:Enabled", "false")).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: true).ConfigureAwait(true);

		Assert.DoesNotContain(context.Response.Headers.Keys, static name => name is "X-Content-Type-Options" or "Referrer-Policy" or "X-Frame-Options" or "Content-Security-Policy" or "Strict-Transport-Security");
		Assert.False(context.Items.ContainsKey(UiSecurityHeadersOptions.NONCE_ITEM_KEY));
	}

	[Theory]
	[InlineData("Ui:SecurityHeaders:ContentTypeOptions", "X-Content-Type-Options")]
	[InlineData("Ui:SecurityHeaders:ReferrerPolicy", "Referrer-Policy")]
	[InlineData("Ui:SecurityHeaders:FrameOptions", "X-Frame-Options")]
	[InlineData("Ui:SecurityHeaders:ContentSecurityPolicy", "Content-Security-Policy")]
	[InlineData("Ui:SecurityHeaders:StrictTransportSecurity", "Strict-Transport-Security")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEmptyOption_SendsNoSuchHeader(string key, string header)
	{
		await using WebApplication app = await StartAsync(Environments.Production, (key, string.Empty)).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: true).ConfigureAwait(true);

		Assert.False(context.Response.Headers.ContainsKey(header));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACustomPolicy_HasItsNonceExpanded()
	{
		await using WebApplication app = await StartAsync(Environments.Production, ("Ui:SecurityHeaders:ContentSecurityPolicy", "script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'")).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		string nonce = (string)context.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY]!;
		Assert.Equal($"script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'", context.Response.Headers["Content-Security-Policy"].ToString());
	}

	[Theory]
	[InlineData("Server", false)]
	[InlineData("WebAssembly", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WasmUnsafeEval_IsAllowedInWebAssemblyModeOnly(string renderMode, bool expected)
	{
		await using WebApplication app = await StartAsync(Environments.Production, ("Ui:RenderMode", renderMode)).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		Assert.Equal(expected, context.Response.Headers["Content-Security-Policy"].ToString().Contains("'wasm-unsafe-eval'", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Server")]
	[InlineData("WebAssembly")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheStyleDirective_AllowsTheNonceOfTheRequest_AndNeverWasmEval(string renderMode)
	{
		await using WebApplication app = await StartAsync(Environments.Production, ("Ui:RenderMode", renderMode)).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		string nonce = (string)context.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY]!;
		string style = context.Response.Headers["Content-Security-Policy"].ToString().Split("; ").Single(static directive => directive.StartsWith("style-src ", StringComparison.Ordinal));
		Assert.Contains($"'nonce-{nonce}'", style, StringComparison.Ordinal);
		Assert.DoesNotContain("wasm-unsafe-eval", style, StringComparison.Ordinal);
		Assert.DoesNotContain("unsafe-inline", style, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAdditionalSources_JoinTheStyleAndFontDirectivesOfTheDefaultPolicy()
	{
		await using WebApplication app = await StartAsync(
			Environments.Production,
			("Ui:SecurityHeaders:AdditionalStyleSources:0", "https://fonts.googleapis.com"),
			("Ui:SecurityHeaders:AdditionalFontSources:0", "https://fonts.gstatic.com")).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		string policy = context.Response.Headers["Content-Security-Policy"].ToString();
		Assert.Matches("style-src 'self' 'nonce-[^']+' 'sha256-[^']+' https://fonts.googleapis.com;", policy);
		Assert.Contains("font-src 'self' data: https://fonts.gstatic.com;", policy, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithOpenIdConnect_TheDefaultPolicyAllowsRequestsToTheIdentityProvider()
	{
		await using WebApplication app = await StartAsync(Environments.Production).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		Assert.Contains("connect-src 'self' https://identity.test;", context.Response.Headers["Content-Security-Policy"].ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Ui:SecurityHeaders:FrameOptions", "ALLOW-FROM https://x.test", "Ui:SecurityHeaders:FrameOptions")]
	[InlineData("Ui:SecurityHeaders:ContentSecurityPolicy", "script-src 'nonce-abc'", "Ui:SecurityHeaders:ContentSecurityPolicy")]
	[InlineData("Ui:SecurityHeaders:AdditionalStyleSources:0", "a b", "Ui:SecurityHeaders:AdditionalStyleSources")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInvalidOption_StopsTheHostAtStartNamingTheKey(string key, string value, string named)
	{
		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(
			async () =>
			{
				await using WebApplication app = await StartAsync(Environments.Production, (key, value)).ConfigureAwait(true);
			}).ConfigureAwait(true);

		Assert.Contains(named, error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRequestNonceService_ReturnsTheNonceOfTheMiddlewareInsideARequest()
	{
		string? seen = null;
		await using WebApplication app = await StartCoreAsync(
			Environments.Production,
			endpoint: context =>
			{
				seen = context.RequestServices.GetRequiredService<IUiRequestNonce>().Nonce;

				return Task.CompletedTask;
			}).ConfigureAwait(true);

		HttpContext context = await SendAsync(app, https: false).ConfigureAwait(true);

		Assert.NotNull(seen);
		Assert.Equal((string)context.Items[UiSecurityHeadersOptions.NONCE_ITEM_KEY]!, seen);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRequestNonceService_ReturnsNullOutsideARequest()
		=> Assert.Null(new UiRequestNonce(new HttpContextAccessor()).Nonce);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRequestNonceService_ReturnsNullWhenNoHeadersAreSent()
	{
		string? seen = "unset";
		await using WebApplication app = await StartCoreAsync(
			Environments.Production,
			endpoint: context =>
			{
				seen = context.RequestServices.GetRequiredService<IUiRequestNonce>().Nonce;

				return Task.CompletedTask;
			},
			("Ui:SecurityHeaders:Enabled", "false")).ConfigureAwait(true);

		await SendAsync(app, https: false).ConfigureAwait(true);

		Assert.Null(seen);
	}

	[Theory]
	[InlineData("default-src 'self'", true)]
	[InlineData("default-src 'self'; Frame-Ancestors https://portal.test", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInteractivePage_KeepsTheFrameworkFrameAncestors_UnlessThePolicyCarriesItsOwn(string policy, bool frameworkDirective)
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(services: services => services.PostConfigure<UiSecurityHeadersOptions>(options =>
		{
			options.ContentSecurityPolicy = policy;
			options.FrameOptions = string.Empty;
		})).ConfigureAwait(true);
		using HttpClient client = host.App.GetTestClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/prefix-probe", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		string[] policies = [.. response.Headers.GetValues("Content-Security-Policy")];
		Assert.Contains(policy, policies);
		Assert.Equal(frameworkDirective, policies.Contains("frame-ancestors 'self'"));
	}

	private static async Task<WebApplication> StartAsync(string environment, params (string Key, string? Value)[] settings)
		=> await StartCoreAsync(environment, endpoint: null, settings).ConfigureAwait(true);

	private static async Task<WebApplication> StartCoreAsync(string environment, RequestDelegate? endpoint, params (string Key, string? Value)[] settings)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(environment);
		builder.Configuration.AddInMemoryCollection(
		[
			.. settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)),
			new KeyValuePair<string, string?>("Authentication:Mode", "Development"),
		]);

		if (environment != Environments.Development)
		{
			// Development mode is allowed in the Development environment only; the test host signs in with the tests' own identity provider otherwise.
			builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
			{
				["Authentication:Mode"] = "Oidc",
				["Authentication:Oidc:Authority"] = "https://identity.test",
				["Authentication:Oidc:ClientId"] = "ui",
			});
		}

		builder.AddUiShellServer();
		WebApplication app = builder.Build();
		app.UseMiddleware<UiSecurityHeadersMiddleware>();
		app.Run(endpoint ?? (static context => context.Response.WriteAsync("ok")));

		try
		{
			await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
		catch
		{
			await app.DisposeAsync().ConfigureAwait(true);
			throw;
		}

		return app;
	}

	private static async Task<HttpContext> SendAsync(WebApplication app, bool https)
		=> await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/probe";
				request.Request.Scheme = https ? "https" : "http";
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);
}
