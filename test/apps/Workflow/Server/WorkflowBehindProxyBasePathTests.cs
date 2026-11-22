// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;
using AngleSharp.Html.Parser;

using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Proves a path prefix of a proxy and a base path of the workflow screens together: behind <c>/app001</c> with
/// <c>WorkflowUi:BasePath</c> <c>workflow-next</c> a user opens <c>/app001/workflow-next/hubs/{hub}/instances</c>, and every
/// redirect and link of the screens stays below both.
/// </summary>
/// <remarks>
/// <para>
/// The two are independent. The host is the real app on Kestrel, behind a <see cref="FrontProxy"/> at <c>/app001</c> that
/// keeps the prefix (the host is told it with <c>Ui:Proxy:PathBase</c>) or strips it and sends <c>X-Forwarded-Prefix</c>. The
/// API is a fake that grants every permission and feature, so the menu holds every entry.
/// </para>
/// <para>
/// The app's start page follows the base path, so the root address, where the brand link of the shell leads, goes on to the
/// entry page of the moved screens. That link is checked by the root address, not among the links below the base path.
/// </para>
/// <para>
/// Server render mode only: the WebAssembly client reads <c>WorkflowUi:BasePath</c> from its own <c>appsettings.json</c>,
/// which an HTTP test never runs.
/// </para>
/// </remarks>
[Collection(nameof(WorkflowServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of an await using declaration has no place for ConfigureAwait; the tests use none.")]
public sealed class WorkflowBehindProxyBasePathTests
{
	private const string PREFIX = "/app001";
	private const string BASE_PATH = "workflow-next";
	private const string PUBLIC_HOST = "apps.example.com";
	private const string HUB = PREFIX + "/" + BASE_PATH + "/hubs/default";
	private const string ADMIN = PREFIX + "/" + BASE_PATH + "/admin";

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheBasePathOfTheScreens_IsRedirectedToTheHub_WithBothPrefixesInTheLocation(FrontProxyMode mode)
	{
		await using ProxiedApp app = await ProxiedApp.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply entry = await app.GetAsync($"{PREFIX}/{BASE_PATH}").ConfigureAwait(true);

		// The redirect is not followed: its address is the proof, and one without both prefixes would leave the app.
		Assert.Equal(HttpStatusCode.Redirect, entry.Status);
		Assert.Equal($"https://{PUBLIC_HOST}{HUB}", entry.Location?.OriginalString);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheRootAddress_IsRedirectedToTheEntryPageOfTheMovedScreens_WhichLeadsToTheHub(FrontProxyMode mode)
	{
		await using ProxiedApp app = await ProxiedApp.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply root = await app.GetAsync($"{PREFIX}/").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, root.Status);
		Assert.Equal($"https://{PUBLIC_HOST}{PREFIX}/{BASE_PATH}", root.Location?.OriginalString);

		Reply entry = await app.GetAsync(root.Location!.AbsolutePath).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, entry.Status);
		Assert.Equal($"https://{PUBLIC_HOST}{HUB}", entry.Location?.OriginalString);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheDeepLinkToTheInstances_IsTheInstanceList_BelowTheBaseOfThePrefix(FrontProxyMode mode)
	{
		await using ProxiedApp app = await ProxiedApp.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply page = await app.GetAsync($"{HUB}/instances").ConfigureAwait(true);
		IDocument document = await ParseAsync(page).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, page.Status);
		Assert.Equal($"{PREFIX}/", document.QuerySelector("base")?.GetAttribute("href"));
		Assert.Equal("Workflows", document.Title);
		Assert.Contains("list:default", app.Api.Calls);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	public async Task TheLinksOfThePage_ResolveBelowBothPrefixes_AndLeadToPages(FrontProxyMode mode)
	{
		await using ProxiedApp app = await ProxiedApp.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reply page = await app.GetAsync($"{HUB}/instances").ConfigureAwait(true);
		IDocument document = await ParseAsync(page).ConfigureAwait(true);

		// As a browser resolves them: against the base address of the document.
		Uri baseAddress = new(new Uri($"https://{PUBLIC_HOST}"), document.QuerySelector("base")!.GetAttribute("href"));
		string[] menu = [.. document.QuerySelectorAll("nav a[href]").Select(anchor => new Uri(baseAddress, anchor.GetAttribute("href")).AbsolutePath).Order(StringComparer.Ordinal)];

		Assert.Equal(
			[
				$"{ADMIN}/hubs",
				$"{ADMIN}/keys",
				$"{ADMIN}/maintenance",
				HUB,
				$"{HUB}/entities",
				$"{HUB}/instances",
				$"{HUB}/runs",
				$"{HUB}/workers",
			],
			menu);

		// Every other link of the page too, but the brand link of the shell, which leads to the root address (see the remarks).
		string[] others = [.. document.QuerySelectorAll("a[href]").Select(static anchor => anchor.GetAttribute("href")!).Where(static href => href != ".").Select(href => new Uri(baseAddress, href).AbsolutePath)];
		Assert.Contains($"{HUB}/start", others);
		Assert.All(others, static path => Assert.StartsWith($"{PREFIX}/{BASE_PATH}/", path, StringComparison.Ordinal));

		// The links of the hub lead to pages of the app.
		foreach (string link in menu.Where(static path => path.StartsWith(HUB, StringComparison.Ordinal)))
		{
			Reply target = await app.GetAsync(link).ConfigureAwait(true);

			Assert.True(target.Status == HttpStatusCode.OK, $"{link}: {(int)target.Status}");
		}
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, $"{PREFIX}/{BASE_PATH}/instances")]
	[InlineData(FrontProxyMode.StripPrefix, $"{PREFIX}/{BASE_PATH}/instances")]
	[InlineData(FrontProxyMode.KeepPrefix, $"{PREFIX}/hubs/default/instances")]
	[InlineData(FrontProxyMode.StripPrefix, $"{PREFIX}/hubs/default/instances")]
	public async Task TheAddressWithoutTheHub_AndTheOneWithoutTheBasePath_AreNotFound(FrontProxyMode mode, string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		await using ProxiedApp app = await ProxiedApp.StartAsync(mode, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Reply page = await app.GetAsync(path).ConfigureAwait(true);
		IDocument document = await ParseAsync(page).ConfigureAwait(true);

		// The app's own page for it, still below the prefix, and no list was asked of the API.
		Assert.Equal(HttpStatusCode.NotFound, page.Status);
		Assert.Equal("Page not found", document.Title);
		Assert.Equal($"{PREFIX}/", document.QuerySelector("base")?.GetAttribute("href"));
		Assert.DoesNotContain("list:default", app.Api.Calls);
	}

	private static async Task<IDocument> ParseAsync(Reply page)
		=> await new HtmlParser().ParseDocumentAsync(page.Body, TestContext.Current.CancellationToken).ConfigureAwait(false);

	/// <summary>What a request through the proxy was answered.</summary>
	private sealed record Reply(HttpStatusCode Status, Uri? Location, string Body);

	/// <summary>The workflow app with the base path on Kestrel, a proxy at the prefix in front of it, and a client of the proxy.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed by DisposeAsync.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The factory's Dispose is the one that restores the environment variables.")]
	private sealed class ProxiedApp : IAsyncDisposable
	{
		private readonly WorkflowServerFactory _factory;
		private readonly WebApplicationFactory<Program> _host;
		private readonly FrontProxy _proxy;
		private readonly HttpClient _client;

		private ProxiedApp(WorkflowServerFactory factory, WebApplicationFactory<Program> host, FrontProxy proxy, HttpClient client, FakeWorkflowApiClient api)
		{
			_factory = factory;
			_host = host;
			_proxy = proxy;
			_client = client;
			Api = api;
		}

		/// <summary>The fake API of the host, which records what it was asked.</summary>
		public FakeWorkflowApiClient Api { get; }

		public static async Task<ProxiedApp> StartAsync(FrontProxyMode mode, CancellationToken cancellationToken)
		{
			Dictionary<string, string> environment = new() { ["WorkflowUi__BasePath"] = BASE_PATH };

			// A proxy that keeps the prefix does not say what it is; the host is told. One that strips it sends the prefix itself.
			if (mode == FrontProxyMode.KeepPrefix)
			{
				environment["Ui__Proxy__PathBase"] = PREFIX;
			}

			FakeWorkflowApiClient api = CreateApi();
			WorkflowServerFactory factory = new(environment: environment);
			WebApplicationFactory<Program>? host = null;
			FrontProxy? proxy = null;

			try
			{
				host = factory.WithClient(api);
				host.UseKestrel(0);
				host.StartServer();
				proxy = await FrontProxy.StartAsync(host.ClientOptions.BaseAddress, PREFIX, mode, PUBLIC_HOST, cancellationToken: cancellationToken).ConfigureAwait(false);
				HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true }) { BaseAddress = proxy.BaseAddress };

				return new ProxiedApp(factory, host, proxy, client, api);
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

		public async Task<Reply> GetAsync(string target)
		{
			using HttpResponseMessage response = await _client.GetAsync(new Uri(target, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
			string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			return new Reply(response.StatusCode, response.Headers.Location, body);
		}

		public async ValueTask DisposeAsync()
		{
			_client.Dispose();
			await _proxy.DisposeAsync().ConfigureAwait(false);
			_host.Dispose();
			_factory.Dispose();
		}

		// Every feature, on top of the fake's every permission: the menu then holds every entry, the administration's included.
		private static FakeWorkflowApiClient CreateApi() => new()
		{
			GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
			{
				TaskHub = "default",
				Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
				Features = new[]
				{
					WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_RUNS, WorkflowApiFeatureNames.ENTITY_QUERY,
					WorkflowApiFeatureNames.WORKER_LIST, WorkflowApiFeatureNames.ADMIN, WorkflowApiFeatureNames.ADMIN_API_KEYS,
					WorkflowApiFeatureNames.ADMIN_MAINTENANCE,
				}.ToDictionary(static feature => feature, static _ => true, StringComparer.Ordinal),
			}),
		};
	}
}
