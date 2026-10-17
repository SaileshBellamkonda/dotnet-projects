// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ui.Shell.Server.Proxy;
using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The proxy settings of the server half of the shell: what stops a host from starting, which senders are trusted, and that
/// a forwarded header of anybody else is ignored.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host owns what is created here.")]
public sealed class UiProxyOptionsTests
{
	private static readonly IPAddress _untrusted = IPAddress.Parse("192.0.2.7");
	private static readonly System.Text.Json.JsonSerializerOptions _json = new(System.Text.Json.JsonSerializerDefaults.Web);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutAnyProxyKey_TheDefaultsAreTheFrameworksOwn()
	{
		UiProxyOptions options = Read([]);

		Assert.True(options.TrustLoopback);
		Assert.Equal(1, options.ForwardLimit);
		Assert.Null(options.PathBase);
		Assert.Empty(options.KnownProxies);
		Assert.Empty(options.KnownIPNetworks);
		Assert.Empty(options.AllowedHosts);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AValidSection_IsBound()
	{
		UiProxyOptions options = Read(
		[
			("Ui:Proxy:PathBase", "/app001"),
			("Ui:Proxy:KnownProxies:0", "10.0.0.5"),
			("Ui:Proxy:KnownProxies:1", "2001:db8::1"),
			("Ui:Proxy:KnownIPNetworks:0", "10.1.0.0/16"),
			("Ui:Proxy:AllowedHosts:0", "apps.example.com"),
			("Ui:Proxy:AllowedHosts:1", "*.example.org"),
			("Ui:Proxy:ForwardLimit", "2"),
			("Ui:Proxy:TrustLoopback", "false"),
		]);

		Assert.Equal("/app001", options.PathBase);
		Assert.Equal(["10.0.0.5", "2001:db8::1"], options.KnownProxies);
		Assert.Equal(["10.1.0.0/16"], options.KnownIPNetworks);
		Assert.Equal(["apps.example.com", "*.example.org"], options.AllowedHosts);
		Assert.Equal(2, options.ForwardLimit);
		Assert.False(options.TrustLoopback);
	}

	[Theory]
	[InlineData("Ui:Proxy:KnownProxies:0", "not-an-address", "Ui:Proxy:KnownProxies")]
	[InlineData("Ui:Proxy:KnownProxies:0", "10.0.0.0/8", "Ui:Proxy:KnownProxies")]
	[InlineData("Ui:Proxy:KnownIPNetworks:0", "10.1.0.0", "Ui:Proxy:KnownIPNetworks")]
	[InlineData("Ui:Proxy:KnownIPNetworks:0", "10.1.0.0/40", "Ui:Proxy:KnownIPNetworks")]
	[InlineData("Ui:Proxy:PathBase", "app001", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app001/", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app?x=1", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app#frag", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app\u0007", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app\r\nX: y", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "//evil.example", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/\\evil.example", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app/../other", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/app/.", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:PathBase", "/%2e%2e", "Ui:Proxy:PathBase")]
	[InlineData("Ui:Proxy:AllowedHosts:0", "http://example.com", "Ui:Proxy:AllowedHosts")]
	[InlineData("Ui:Proxy:AllowedHosts:0", "exa mple.com", "Ui:Proxy:AllowedHosts")]
	[InlineData("Ui:Proxy:AllowedHosts:0", "", "Ui:Proxy:AllowedHosts")]
	[InlineData("Ui:Proxy:AllowedHosts:0", "example.com/path", "Ui:Proxy:AllowedHosts")]
	[InlineData("Ui:Proxy:ForwardLimit", "0", "Ui:Proxy:ForwardLimit")]
	[InlineData("Ui:Proxy:ForwardLimit", "-1", "Ui:Proxy:ForwardLimit")]
	[InlineData("Ui:Proxy:ForwardLimit", "many", "Ui:Proxy:ForwardLimit")]
	[InlineData("Ui:Proxy:TrustLoopback", "maybe", "Ui:Proxy:TrustLoopback")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ABadEntry_StopsTheHostAndNamesItsKey(string key, string value, string expectedKey)
	{
		WebApplicationBuilder builder = Builder(Environments.Development, (key, value));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());

		Assert.Contains(expectedKey, error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEmptyPathBase_MeansNone()
	{
		Assert.True(string.IsNullOrEmpty(Read([("Ui:Proxy:PathBase", "")]).PathBase));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheLoopbackProxiesAreTrustedByDefault()
	{
		ForwardedHeadersOptions options = Assert.IsType<ForwardedHeadersOptions>(new UiProxyOptions().ToForwardedHeadersOptions());

		Assert.Equal([IPAddress.IPv6Loopback], options.KnownProxies);
		Assert.Equal(["127.0.0.0/8"], options.KnownIPNetworks.Select(static network => network.ToString()));
		Assert.Equal(1, options.ForwardLimit);
		Assert.Equal(
			ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedPrefix,
			options.ForwardedHeaders);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ConfiguredProxiesAreAddedToTheLoopbackOnes()
	{
		UiProxyOptions proxy = new()
		{
			KnownProxies = { "10.0.0.5" },
			KnownIPNetworks = { "10.1.0.0/16" },
			AllowedHosts = { "apps.example.com" },
			ForwardLimit = 2,
		};

		ForwardedHeadersOptions options = Assert.IsType<ForwardedHeadersOptions>(proxy.ToForwardedHeadersOptions());

		Assert.Equal([IPAddress.IPv6Loopback, IPAddress.Parse("10.0.0.5")], options.KnownProxies);
		Assert.Equal(["127.0.0.0/8", "10.1.0.0/16"], options.KnownIPNetworks.Select(static network => network.ToString()));
		Assert.Equal(["apps.example.com"], options.AllowedHosts);
		Assert.Equal(2, options.ForwardLimit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutTheLoopback_OnlyTheConfiguredProxiesAreTrusted()
	{
		UiProxyOptions proxy = new() { TrustLoopback = false, KnownProxies = { "10.0.0.5" } };

		ForwardedHeadersOptions options = Assert.IsType<ForwardedHeadersOptions>(proxy.ToForwardedHeadersOptions());

		Assert.Equal([IPAddress.Parse("10.0.0.5")], options.KnownProxies);
		Assert.Empty(options.KnownIPNetworks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutTheLoopbackAndNothingConfigured_NobodyIsTrustedAndNoMiddlewareIsAsked()
	{
		// An empty pair of lists in the framework's middleware trusts every sender, so it must never be built.
		Assert.Null(new UiProxyOptions { TrustLoopback = false }.ToForwardedHeadersOptions());
	}

	[Theory]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, true)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(false, false, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoConfigurationEndsWithBothKnownListsEmpty(bool trustLoopback, bool proxies, bool networks)
	{
		UiProxyOptions proxy = new() { TrustLoopback = trustLoopback };

		if (proxies)
		{
			proxy.KnownProxies.Add("10.0.0.5");
		}

		if (networks)
		{
			proxy.KnownIPNetworks.Add("10.1.0.0/16");
		}

		ForwardedHeadersOptions? options = proxy.ToForwardedHeadersOptions();

		if (options is not null)
		{
			Assert.True(options.KnownProxies.Count + options.KnownIPNetworks.Count > 0);
		}
		else
		{
			Assert.False(trustLoopback || proxies || networks);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFilterIsRegisteredOnce()
	{
		WebApplicationBuilder builder = Builder(Environments.Development);

		builder.AddUiShellServer();

		Assert.Single(builder.Services, static descriptor => descriptor.ServiceType == typeof(IStartupFilter) && descriptor.ImplementationInstance is UiProxyStartupFilter);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHeaderOfAnUntrustedSender_IsIgnored()
	{
		await using WebApplication app = await StartAsync([]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, _untrusted).ConfigureAwait(true);

		Assert.Equal("http", seen.Scheme);
		Assert.Equal("inner.test", seen.Host);
		Assert.Equal(string.Empty, seen.PathBase);
		Assert.Equal(_untrusted.ToString(), seen.RemoteAddress);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHeaderOfALoopbackSender_IsAppliedByDefault()
	{
		await using WebApplication app = await StartAsync([]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback).ConfigureAwait(true);

		Assert.Equal("https", seen.Scheme);
		Assert.Equal("apps.example.com", seen.Host);
		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("203.0.113.9", seen.RemoteAddress);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHeaderOfALoopbackSender_IsIgnoredWhenTheLoopbackIsNotTrusted()
	{
		await using WebApplication app = await StartAsync([("Ui:Proxy:TrustLoopback", "false")]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback).ConfigureAwait(true);

		Assert.Equal("http", seen.Scheme);
		Assert.Equal("inner.test", seen.Host);
		Assert.Equal(string.Empty, seen.PathBase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredProxy_IsTrustedAndAnotherSenderStillIsNot()
	{
		(string, string?)[] settings = [("Ui:Proxy:TrustLoopback", "false"), ("Ui:Proxy:KnownProxies:0", "192.0.2.1")];

		await using WebApplication trusted = await StartAsync(settings).ConfigureAwait(true);
		Seen fromTheProxy = await SendAsync(trusted, IPAddress.Parse("192.0.2.1")).ConfigureAwait(true);

		await using WebApplication other = await StartAsync(settings).ConfigureAwait(true);
		Seen fromElsewhere = await SendAsync(other, _untrusted).ConfigureAwait(true);

		Assert.Equal("https", fromTheProxy.Scheme);
		Assert.Equal("/app001", fromTheProxy.PathBase);
		Assert.Equal("http", fromElsewhere.Scheme);
		Assert.Equal("inner.test", fromElsewhere.Host);
		Assert.Equal(string.Empty, fromElsewhere.PathBase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANetworkOfAConfiguredRange_IsTrusted()
	{
		(string, string?)[] settings = [("Ui:Proxy:TrustLoopback", "false"), ("Ui:Proxy:KnownIPNetworks:0", "10.1.0.0/16")];

		await using WebApplication inside = await StartAsync(settings).ConfigureAwait(true);
		Seen fromInside = await SendAsync(inside, IPAddress.Parse("10.1.4.4")).ConfigureAwait(true);

		await using WebApplication outside = await StartAsync(settings).ConfigureAwait(true);
		Seen fromOutside = await SendAsync(outside, IPAddress.Parse("10.2.4.4")).ConfigureAwait(true);

		Assert.Equal("https", fromInside.Scheme);
		Assert.Equal("http", fromOutside.Scheme);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHostOutsideTheAllowedHosts_IsNotApplied()
	{
		await using WebApplication app = await StartAsync([("Ui:Proxy:AllowedHosts:0", "other.example.com")]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback).ConfigureAwait(true);

		Assert.Equal("inner.test", seen.Host);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostThatSetsNoProxyKey_StartsAndServesAsBefore()
	{
		await using WebApplication app = await StartAsync([]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback, forwardedHeaders: false).ConfigureAwait(true);

		Assert.Equal("http", seen.Scheme);
		Assert.Equal("inner.test", seen.Host);
		Assert.Equal(string.Empty, seen.PathBase);
	}

	[Theory]
	[InlineData("//evil.example")]
	[InlineData("/\\evil.example")]
	[InlineData("/%2F%2Fevil.example")]
	[InlineData("/")]
	[InlineData("/app/../other")]
	[InlineData("/app/%2E%2E")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedPrefixThatIsNoPathPrefix_IsIgnored_AndTheOtherHeadersStillApply(string prefix)
	{
		await using WebApplication app = await StartAsync([]).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback, prefix: prefix).ConfigureAwait(true);

		Assert.Equal(string.Empty, seen.PathBase);
		Assert.Equal("https", seen.Scheme);
		Assert.Equal("apps.example.com", seen.Host);
	}

	private static UiProxyOptions Read((string Key, string? Value)[] settings)
	{
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(
			[
				.. settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)),
				new KeyValuePair<string, string?>("Authentication:Mode", "Development"),
			])
			.Build();

		return UiShellServerSettings.Read(configuration, "Authentication").Proxy;
	}

	private static WebApplicationBuilder Builder(string environment, params (string Key, string? Value)[] settings)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(environment);
		builder.Configuration.AddInMemoryCollection(
		[
			.. settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)),
			new KeyValuePair<string, string?>("Authentication:Mode", "Development"),
		]);

		return builder;
	}

	private static async Task<WebApplication> StartAsync((string Key, string? Value)[] settings)
	{
		WebApplicationBuilder builder = Builder(Environments.Development, settings);
		builder.AddUiShellServer();
		WebApplication app = builder.Build();
		app.MapGet("/probe", static (Microsoft.AspNetCore.Http.HttpContext context) => Microsoft.AspNetCore.Http.Results.Json(new Seen(
			context.Request.Scheme,
			context.Request.Host.Value ?? string.Empty,
			context.Request.PathBase.Value ?? string.Empty,
			context.Connection.RemoteIpAddress?.ToString() ?? string.Empty)));
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		return app;
	}

	private static async Task<Seen> SendAsync(WebApplication app, IPAddress sender, bool forwardedHeaders = true, string prefix = "/app001")
	{
		TestServer server = app.GetTestServer();
		Microsoft.AspNetCore.Http.HttpContext context = await server.SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Scheme = "http";
				request.Request.Host = new Microsoft.AspNetCore.Http.HostString("inner.test");
				request.Request.Path = "/probe";
				request.Connection.RemoteIpAddress = sender;

				if (forwardedHeaders)
				{
					request.Request.Headers["X-Forwarded-For"] = "203.0.113.9";
					request.Request.Headers["X-Forwarded-Proto"] = "https";
					request.Request.Headers["X-Forwarded-Host"] = "apps.example.com";
					request.Request.Headers["X-Forwarded-Prefix"] = prefix;
				}
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Seen? seen = await System.Text.Json.JsonSerializer.DeserializeAsync<Seen>(context.Response.Body, _json, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		return Assert.IsType<Seen>(seen);
	}

	private sealed record Seen(string Scheme, string Host, string PathBase, string RemoteAddress);
}
