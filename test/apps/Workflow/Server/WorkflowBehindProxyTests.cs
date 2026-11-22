// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;
using AngleSharp.Html.Parser;

using GoldBull.Ui.TestIdentityProvider;

using Microsoft.AspNetCore.Http.Features;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Proves the workflow app works under a path prefix behind a reverse proxy, whether the proxy keeps the prefix in the path
/// or strips it: the base address of the page, the entry redirects, the static assets, the links of the menu and the API
/// forwarder of the browser mode.
/// </summary>
/// <remarks>
/// <para>
/// The app is the real host on Kestrel, with its default (empty) base path; a <see cref="FrontProxy"/> serves it at
/// <c>/app001</c>. A proxy that keeps the prefix needs the host told so (<c>Ui:Proxy:PathBase</c>); one that strips it sends
/// <c>X-Forwarded-Prefix</c> and the host needs nothing, which is the point of the second case. The host takes the API as
/// a fake, as <see cref="WorkflowPagesTests"/> does, except where the forwarder is the subject: there it forwards to a probe
/// that reports what it was asked.
/// </para>
/// </remarks>
[Collection(nameof(WorkflowServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of an await using declaration has no place for ConfigureAwait; the tests use none.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowBehindProxyTests
{
	private const string PREFIX = "/app001";
	private const string PUBLIC_HOST = "apps.example.com";

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task ThePage_HasABaseAddressOfThePrefix(FrontProxyMode mode)
	{
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply page = await app.GetAsync($"{PREFIX}/hubs/default").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, page.Status);
		Assert.Contains($"<base href=\"{PREFIX}/\"", page.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheEntryAddressOfThePrefix_LeadsToTheStartPageAndOnToTheHub_WithThePrefixInEveryRedirect(FrontProxyMode mode)
	{
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply entry = await app.GetAsync($"{PREFIX}/").ConfigureAwait(true);
		Reply start = await app.GetAsync(entry.Location!.AbsolutePath).ConfigureAwait(true);
		Reply hub = await app.GetAsync(start.Location!.AbsolutePath).ConfigureAwait(true);

		// A redirect without the prefix is the defect: the browser would leave the app for the root of the public host.
		Assert.Equal(HttpStatusCode.Redirect, entry.Status);
		Assert.Equal($"https://{PUBLIC_HOST}{PREFIX}/hubs", entry.Location.GetLeftPart(UriPartial.Path));
		Assert.Equal(HttpStatusCode.Redirect, start.Status);
		Assert.Equal($"https://{PUBLIC_HOST}{PREFIX}/hubs/default", start.Location.GetLeftPart(UriPartial.Path));
		Assert.Equal(HttpStatusCode.OK, hub.Status);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheStaticAssets_AreServedUnderThePrefix_AtTheAddressesThePageNames(FrontProxyMode mode)
	{
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reply page = await app.GetAsync($"{PREFIX}/hubs/default").ConfigureAwait(true);
		IDocument document = await new HtmlParser().ParseDocumentAsync(page.Body, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// The framework script and a style of the shell, as the page writes them: relative to its base address.
		string framework = document.QuerySelectorAll("script[src]").Select(static script => script.GetAttribute("src")!).Single(static source => source.StartsWith("_framework/blazor.web.", StringComparison.Ordinal));
		string style = document.QuerySelectorAll("link[rel=stylesheet]").Select(static link => link.GetAttribute("href")!).First(static href => href.StartsWith("_content/GoldBull.Ui.Shell/shell.", StringComparison.Ordinal));

		foreach (string asset in new[] { framework, style })
		{
			Reply response = await app.GetAsync($"{PREFIX}/{asset}").ConfigureAwait(true);

			Assert.True(response.Status == HttpStatusCode.OK, $"{asset}: {(int)response.Status}");
			Assert.NotEmpty(response.Body);
		}
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheLinksOfTheMenu_AreRelativeToTheBase_AndLeadToPagesUnderThePrefix(FrontProxyMode mode)
	{
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reply page = await app.GetAsync($"{PREFIX}/hubs/default").ConfigureAwait(true);
		IDocument document = await new HtmlParser().ParseDocumentAsync(page.Body, TestContext.Current.CancellationToken).ConfigureAwait(true);

		string[] links = [.. document.QuerySelectorAll("a[href]").Select(static anchor => anchor.GetAttribute("href")!).Distinct(StringComparer.Ordinal)];

		Assert.Contains("hubs/default/instances", links);
		// Not one of them starts with a slash: a link of the root would leave the prefix.
		Assert.All(links, static link => Assert.False(link.StartsWith('/'), link));

		// Resolved against the base, as the browser does, a link leads to a page of the app.
		Reply instances = await app.GetAsync($"{PREFIX}/hubs/default/instances").ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, instances.Status);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, "/hubs/default")]
	[InlineData(FrontProxyMode.StripPrefix, "/hubs/default")]
	[InlineData(FrontProxyMode.KeepPrefix, "/app001x/hubs/default")]
	[InlineData(FrontProxyMode.StripPrefix, "/app001x/hubs/default")]
	public async Task TheAddressesOutsideThePrefix_AreAnsweredNotFoundByTheProxy(FrontProxyMode mode, string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply response = await app.GetAsync(path).ConfigureAwait(true);

		// The proxy answers it itself: nothing of the app is in the body.
		Assert.Equal(HttpStatusCode.NotFound, response.Status);
		Assert.Empty(response.Body);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task ThePrefixTwice_IsTheNotFoundPageOfTheApp_NotTheDashboard(FrontProxyMode mode)
	{
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply response = await app.GetAsync($"{PREFIX}{PREFIX}/hubs/default").ConfigureAwait(true);

		// A host that added the prefix a second time would serve the dashboard here.
		Assert.Equal(HttpStatusCode.NotFound, response.Status);
		Assert.Contains("Page not found", response.Body, StringComparison.Ordinal);
		Assert.DoesNotContain("hubs/default/instances", response.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheApiForwarderOfTheBrowserMode_AnswersUnderThePrefix_AndReachesTheApiWithThePathAsWritten(FrontProxyMode mode)
	{
		await using ApiProbe api = await ApiProbe.StartAsync().ConfigureAwait(true);
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken, UiRenderMode.WebAssembly, api.Address).ConfigureAwait(true);

		Reply response = await app.GetAsync(
			$"{PREFIX}/{UiHostEndpoints.FORWARDER_PATH}/{WorkflowUiModule.API_NAME}/hubs/default/instances?top=5",
			(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE)).ConfigureAwait(true);

		Assert.True(response.Status == HttpStatusCode.OK, $"{(int)response.Status} {response.Body}");
		Assert.Equal("/hubs/default/instances?top=5", response.Body);
		Assert.Equal("/hubs/default/instances?top=5", Assert.Single(api.Targets));
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheApiForwarder_IsNotReachedOutsideThePrefix_NorWithoutItsHeader(FrontProxyMode mode)
	{
		await using ApiProbe api = await ApiProbe.StartAsync().ConfigureAwait(true);
		await using ProxiedWorkflow app = await ProxiedWorkflow.StartAsync(mode, TestContext.Current.CancellationToken, UiRenderMode.WebAssembly, api.Address).ConfigureAwait(true);
		string forwarder = $"{UiHostEndpoints.FORWARDER_PATH}/{WorkflowUiModule.API_NAME}/hubs/default/instances";
		(string, string) header = (UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE);

		Reply outside = await app.GetAsync($"/{forwarder}", header).ConfigureAwait(true);
		Reply withoutHeader = await app.GetAsync($"{PREFIX}/{forwarder}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, outside.Status);
		Assert.Equal(HttpStatusCode.Forbidden, withoutHeader.Status);
		Assert.Empty(api.Targets);
	}


	/// <summary>What a request through the proxy was answered.</summary>
	private sealed record Reply(HttpStatusCode Status, Uri? Location, string Body);

	/// <summary>The workflow app on Kestrel, a proxy at the prefix in front of it, and a client of the proxy.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed by DisposeAsync.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The factory's Dispose is the one that restores the environment variables.")]
	private sealed class ProxiedWorkflow : IAsyncDisposable
	{
		private readonly WorkflowServerFactory _factory;
		private readonly WebApplicationFactory<Program>? _host;
		private readonly FrontProxy _proxy;
		private readonly HttpClient _client;

		private ProxiedWorkflow(WorkflowServerFactory factory, WebApplicationFactory<Program>? host, FrontProxy proxy, HttpClient client)
		{
			_factory = factory;
			_host = host;
			_proxy = proxy;
			_client = client;
		}

		public static async Task<ProxiedWorkflow> StartAsync(FrontProxyMode mode, CancellationToken cancellationToken, UiRenderMode renderMode = UiRenderMode.Server, Uri? api = null)
		{
			// A proxy that keeps the prefix does not say what it is; the host is told. One that strips it sends the prefix itself.
			Dictionary<string, string>? environment = mode == FrontProxyMode.KeepPrefix ? new() { ["Ui__Proxy__PathBase"] = PREFIX } : null;
			WorkflowServerFactory factory = new(workflowApiBaseAddress: api, renderMode: renderMode, environment: environment);
			WebApplicationFactory<Program>? host = null;
			FrontProxy? proxy = null;
			HttpClient? client;

			try
			{
				WebApplicationFactory<Program> served = renderMode == UiRenderMode.Server ? host = factory.WithClient(new FakeWorkflowApiClient()) : factory;
				served.UseKestrel(0);
				served.StartServer();
				proxy = await FrontProxy.StartAsync(served.ClientOptions.BaseAddress, PREFIX, mode, PUBLIC_HOST, cancellationToken: cancellationToken).ConfigureAwait(false);
				client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true }) { BaseAddress = proxy.BaseAddress };

				return new ProxiedWorkflow(factory, host, proxy, client);
			}
			catch
			{
				if (proxy is not null)
				{
					await proxy.DisposeAsync().ConfigureAwait(false);
				}

				host?.Dispose();
				factory.Dispose();
				throw;
			}
		}

		public async Task<Reply> GetAsync(string target, params (string Name, string Value)[] headers)
		{
			using HttpRequestMessage request = new(HttpMethod.Get, new Uri(target, UriKind.Relative));

			foreach ((string name, string value) in headers)
			{
				request.Headers.Add(name, value);
			}

			using HttpResponseMessage response = await _client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
			string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			return new Reply(response.StatusCode, response.Headers.Location, body);
		}

		public async ValueTask DisposeAsync()
		{
			_client.Dispose();
			await _proxy.DisposeAsync().ConfigureAwait(false);
			_host?.Dispose();
			_factory.Dispose();
		}
	}

	/// <summary>An API that answers every request with the target it was asked for.</summary>
	private sealed class ApiProbe : IAsyncDisposable
	{
		private readonly WebApplication _app;

		private ApiProbe(WebApplication app, ConcurrentQueue<string> targets)
		{
			_app = app;
			Targets = targets;
			Address = new Uri(app.Urls.First());
		}

		public Uri Address { get; }

		public ConcurrentQueue<string> Targets { get; }

		public static async Task<ApiProbe> StartAsync()
		{
			WebApplicationBuilder builder = WebApplication.CreateBuilder();
			builder.WebHost.UseUrls("http://127.0.0.1:0");
			builder.Logging.ClearProviders();
			WebApplication app = builder.Build();
			ConcurrentQueue<string> targets = new();

			app.Run(async context =>
			{
				string target = context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget;
				targets.Enqueue(target);
				await context.Response.WriteAsync(target).ConfigureAwait(false);
			});

			await app.StartAsync().ConfigureAwait(false);

			return new ApiProbe(app, targets);
		}

		public async ValueTask DisposeAsync() => await _app.DisposeAsync().ConfigureAwait(false);
	}
}
