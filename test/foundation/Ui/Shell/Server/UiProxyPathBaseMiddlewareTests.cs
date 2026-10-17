// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ui.Shell.Server.Proxy;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The path prefix from configuration: that it is taken once however it arrives, and that it matches at a segment boundary.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host owns what is created here.")]
public sealed class UiProxyPathBaseMiddlewareTests
{
	private static readonly System.Text.Json.JsonSerializerOptions _json = new(System.Text.Json.JsonSerializerDefaults.Web);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheStandardUsePathBase_DoublesAPrefixTheForwardedHeaderAlreadySet()
	{
		// The defect this middleware exists for, in the framework as it is: a proxy that keeps the prefix and also sends the
		// header, with the same prefix configured.
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		await using WebApplication app = builder.Build();
		app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedPrefix });
		app.UsePathBase("/app001");
		app.Run(static context => context.Response.WriteAsync(context.Request.PathBase.Value ?? string.Empty));
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/app001/probe";
				request.Request.Headers["X-Forwarded-Prefix"] = "/app001";
				request.Connection.RemoteIpAddress = IPAddress.Loopback;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using StreamReader reader = new(context.Response.Body);

		Assert.Equal("/app001/app001", await reader.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("", "/app001/orders", "/app001", "/orders")]
	[InlineData("/app001", "/app001/orders", "/app001", "/orders")]
	[InlineData("/outer", "/app001/orders", "/outer/app001", "/orders")]
	[InlineData("", "/app001", "/app001", "")]
	[InlineData("", "/app001/", "/app001", "/")]
	[InlineData("", "/APP001/orders", "/APP001", "/orders")]
	[InlineData("/app001", "/APP001/orders", "/app001", "/orders")]
	[InlineData("", "/app001/a/b", "/app001", "/a/b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMatchingPath_TakesThePrefixOnce(string pathBase, string path, string expectedPathBase, string expectedPath)
	{
		(PathString PathBase, PathString Path) seen = await RunAsync(pathBase, path).ConfigureAwait(true);

		Assert.Equal(expectedPathBase, seen.PathBase.Value);
		Assert.Equal(expectedPath, seen.Path.Value);
	}

	[Theory]
	[InlineData("", "/app001x/orders")]
	[InlineData("", "/app0015")]
	[InlineData("", "/app00")]
	[InlineData("", "/other/app001/orders")]
	[InlineData("", "/")]
	[InlineData("/outer", "/orders")]
	[InlineData("/app001", "/orders")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APathThatDoesNotStartWithThePrefixAtASegmentBoundary_PassesUnchanged(string pathBase, string path)
	{
		(PathString PathBase, PathString Path) seen = await RunAsync(pathBase, path).ConfigureAwait(true);

		Assert.Equal(pathBase, seen.PathBase.Value ?? string.Empty);
		Assert.Equal(path, seen.Path.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheQueryString_IsKept()
	{
		DefaultHttpContext context = new();
		context.Request.Path = "/app001/orders";
		context.Request.QueryString = new QueryString("?a=1&b=%2F");
		QueryString? seen = null;

		await new UiProxyPathBaseMiddleware(
			next: inner =>
			{
				seen = inner.Request.QueryString;
				return Task.CompletedTask;
			},
			"/app001").InvokeAsync(context).ConfigureAwait(true);

		Assert.Equal("?a=1&b=%2F", seen?.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterTheRestOfThePipeline_ThePathAndThePathBaseAreWhatTheyWere()
	{
		DefaultHttpContext context = new();
		context.Request.PathBase = "/outer";
		context.Request.Path = "/app001/orders";

		await new UiProxyPathBaseMiddleware(static _ => Task.CompletedTask, "/app001").InvokeAsync(context).ConfigureAwait(true);

		Assert.Equal("/outer", context.Request.PathBase.Value);
		Assert.Equal("/app001/orders", context.Request.Path.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredPrefixWithAKeptPrefixAndTheSameHeader_IsTakenOnce()
	{
		await using WebApplication app = await StartAsync(("Ui:Proxy:PathBase", "/app001")).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback, "/app001/probe", "/app001").ConfigureAwait(true);

		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("/probe", seen.Path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredPrefixAlone_IsTakenFromTheConfigurationForAnySender()
	{
		await using WebApplication app = await StartAsync(("Ui:Proxy:PathBase", "/app001")).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Parse("192.0.2.7"), "/app001/probe", header: null).ConfigureAwait(true);

		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("/probe", seen.Path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHeaderFromAnUntrustedSender_AddsNothingToTheConfiguredPrefix()
	{
		await using WebApplication app = await StartAsync(("Ui:Proxy:PathBase", "/app001")).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Parse("192.0.2.7"), "/app001/probe", "/evil").ConfigureAwait(true);

		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("/probe", seen.Path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHeaderThatDiffersFromTheConfiguredPrefix_AddsUp()
	{
		await using WebApplication app = await StartAsync(("Ui:Proxy:PathBase", "/app001")).ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback, "/app001/probe", "/outer").ConfigureAwait(true);

		Assert.Equal("/outer/app001", seen.PathBase);
		Assert.Equal("/probe", seen.Path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHeaderWithoutAConfiguredPrefix_IsAppliedAsItIs()
	{
		await using WebApplication app = await StartAsync().ConfigureAwait(true);

		Seen seen = await SendAsync(app, IPAddress.Loopback, "/probe", "/app001").ConfigureAwait(true);

		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("/probe", seen.Path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutAConfiguredPrefix_NoPrefixIsStripped()
	{
		await using WebApplication app = await StartAsync().ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/app001/probe";
				request.Connection.RemoteIpAddress = IPAddress.Loopback;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALookAlikeOfTheConfiguredPrefix_IsNotTakenForIt()
	{
		await using WebApplication app = await StartAsync(("Ui:Proxy:PathBase", "/app001")).ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/app001x/probe";
				request.Connection.RemoteIpAddress = IPAddress.Loopback;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
	}

	private static async Task<(PathString PathBase, PathString Path)> RunAsync(string pathBase, string path)
	{
		DefaultHttpContext context = new();
		context.Request.PathBase = pathBase;
		context.Request.Path = path;
		(PathString, PathString) seen = default;

		await new UiProxyPathBaseMiddleware(
			next: inner =>
			{
				seen = (inner.Request.PathBase, inner.Request.Path);
				return Task.CompletedTask;
			},
			"/app001").InvokeAsync(context).ConfigureAwait(true);

		return seen;
	}

	private static async Task<WebApplication> StartAsync(params (string Key, string? Value)[] settings)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection(
		[
			.. settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)),
			new KeyValuePair<string, string?>("Authentication:Mode", "Development"),
		]);
		builder.AddUiShellServer();
		WebApplication app = builder.Build();
		app.MapGet("/probe", static (HttpContext context) => Results.Json(new Seen(context.Request.PathBase.Value ?? string.Empty, context.Request.Path.Value ?? string.Empty)));
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		return app;
	}

	private static async Task<Seen> SendAsync(WebApplication app, IPAddress sender, string path, string? header)
	{
		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = path;
				request.Connection.RemoteIpAddress = sender;

				if (header is not null)
				{
					request.Request.Headers["X-Forwarded-Prefix"] = header;
				}
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
		Seen? seen = await System.Text.Json.JsonSerializer.DeserializeAsync<Seen>(context.Response.Body, _json, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return Assert.IsType<Seen>(seen);
	}

	private sealed record Seen(string PathBase, string Path);
}
