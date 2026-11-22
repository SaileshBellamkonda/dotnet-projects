// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using AngleSharp.Dom;
using AngleSharp.Html.Parser;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Proves the host itself is wired correctly - route discovery, options binding, the shell around the workflow module
/// and its sign-in - not just that the pages render in isolation (that is <c>Workflow.Ui.Tests</c>'s job).
/// </summary>
/// <remarks>
/// Both original regression cases were real bugs, caught only by hitting the live host end to end: <c>Program.cs</c>
/// once mapped Razor components with no additional assemblies, so ASP.NET Core registered zero page endpoints at all
/// and every route 404'd with an empty body; and <c>WorkflowUiOptions.DefaultTaskHub</c> was <c>required init</c>,
/// which the configuration binder silently leaves at its default, so every page queried an empty <c>{taskHub}</c> route
/// segment. A build-time or component-level test could not have caught either — both require the actual ASP.NET Core
/// pipeline running end to end.
/// </remarks>
[Collection(nameof(WorkflowServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPagesTests
{
	[Fact]
	public async Task TheRootAddress_LandsOnTheDashboard()
	{
		FakeWorkflowApiClient fakeClient = new();
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		// The client followed the redirects, so this is where the root address led: to the shell's start page, then to the hub.
		Assert.Equal("/hubs/default", response.RequestMessage!.RequestUri!.AbsolutePath);
		Assert.Contains("counts:default", fakeClient.Calls);
	}

	[Fact]
	public async Task TheRootAddress_OfAHostWithAnotherDefaultHub_LandsOnThatHub()
	{
		// The entry address leads only to a hub the API lists for the user.
		FakeWorkflowApiClient fakeClient = new() { ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "orders" }] }) };
		using WorkflowServerFactory factory = new(taskHub: "orders");
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("/hubs/orders", response.RequestMessage!.RequestUri!.AbsolutePath);
		Assert.Contains("counts:orders", fakeClient.Calls);
	}

	[Theory]
	[InlineData("/workflow/instances")]
	[InlineData("/instances")]
	[InlineData("/workflow")]
	public async Task TheAddressesOfBefore_AnswerNotFound(string path)
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		(HttpStatusCode status, _) = await GetAsync(client, path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, status);
	}

	[Theory]
	[InlineData("/hubs")]
	public async Task TheEntryAddress_IsAnHttpRedirectToTheConfiguredHub(string path)
	{
		FakeWorkflowApiClient fakeClient = new();
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

		using HttpResponseMessage response = await client
			.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// The prerender of a page that navigates is answered by the host as a plain redirect, with the absolute address.
		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.NotNull(response.Headers.Location);
		Assert.Equal("http://localhost/hubs/default", response.Headers.Location.OriginalString);
		// The page asks the API for the hub list, once, and for nothing else; only the navigation of the shell reads the discovery document.
		Assert.Single(fakeClient.Calls, static call => call == "hubs");
		Assert.All(fakeClient.Calls.Where(static call => call != "hubs"), static call => Assert.Equal("entrypoint:default", call));
	}

	[Fact]
	public async Task TheEntryAddress_LeadsToTheHubTheBrowserSendsAsTheLastUsed()
	{
		FakeWorkflowApiClient fakeClient = new()
		{
			ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "orders" }] }),
		};
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
		// What the browser's store writes: a cookie named after the hash of the name of the signed-in user (the development
		// user of this host), holding the JSON of the hub, escaped as the script of the browser escapes it.
		string name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Developer")))[..32];
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("/hubs", UriKind.Relative));
		request.Headers.Add("Cookie", $"ui.pref.workflow.last-hub-{name}={Uri.EscapeDataString("\"orders\"")}");

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.Equal("http://localhost/hubs/orders", response.Headers.Location?.OriginalString);
		// The page asks the API for the hub list, once, and for nothing else; only the navigation of the shell reads the discovery document.
		Assert.Single(fakeClient.Calls, static call => call == "hubs");
		Assert.All(fakeClient.Calls.Where(static call => call != "hubs"), static call => Assert.Equal("entrypoint:default", call));
	}

	[Fact]
	public async Task TheEntryAddress_IgnoresACookieThatHoldsNoHub()
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
		string name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Developer")))[..32];
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("/hubs", UriKind.Relative));
		request.Headers.Add("Cookie", $"ui.pref.workflow.last-hub-{name}={Uri.EscapeDataString("\"..\"")}");

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("http://localhost/hubs/default", response.Headers.Location?.OriginalString);
	}

	[Fact]
	public void TheHostsCallsToTheApi_GoThroughTheRequestTimeoutHandler_OfThirtySecondsUnlessConfigured()
	{
		// The registration is AddWorkflowUi, called by Program.cs: what a host's own screens wait for an API that never
		// answers is decided there, whatever the pages do. The client of the test is replaced, so this looks at the pipeline.
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());

		List<DelegatingHandler> pipeline = [];
		HttpMessageHandler? handler = host.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WorkflowUiModule.API_NAME);

		while (handler is DelegatingHandler delegating)
		{
			pipeline.Add(delegating);
			handler = delegating.InnerHandler;
		}

		Assert.Single(pipeline.OfType<WorkflowApiTimeoutHandler>());
		Assert.Equal(TimeSpan.FromSeconds(30), host.Services.GetRequiredService<IOptions<WorkflowApiClientOptions>>().Value.RequestTimeout);
	}

	[Fact]
	public async Task Workflows_RendersTheListFromTheConfiguredTaskHub()
	{
		FakeWorkflowApiClient fakeClient = new()
		{
			ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance("i-1")] }),
		};
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient();

		(HttpStatusCode status, string body) = await GetAsync(client, "/hubs/default/instances").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Contains(">Workflows<", body, StringComparison.Ordinal);
		Assert.Contains("i-1", body, StringComparison.Ordinal);
		// The shell links the style sheet the module asks for.
		Assert.Contains("_content/GoldBull.Workflow.Ui/workflow-ui", body, StringComparison.Ordinal);
		// The factory turns the font service off, so that no browser of a test asks Google for anything.
		Assert.DoesNotContain("fonts.googleapis.com", body, StringComparison.Ordinal);

		// Regression guard for the DefaultTaskHub bug: a client asked with an EMPTY hub would show up as "list:".
		Assert.Contains("list:default", fakeClient.Calls);
	}

	[Fact]
	public async Task WorkflowDetail_RendersTheRequestedInstance()
	{
		FakeWorkflowApiClient fakeClient = new() { GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("i-1")) };
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient();

		(HttpStatusCode status, string body) = await GetAsync(client, "/hubs/default/instances/i-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Contains("Sample", body, StringComparison.Ordinal);

		// Regression guard, same as above: proves route discovery reached a page ASP.NET Core would otherwise
		// never have registered, and that the taskHub segment was not empty.
		Assert.Contains("get:default:i-1", fakeClient.Calls);
	}

	[Fact]
	public async Task AWorkflowPage_LinksTheStyleSheetsOfItsOwnHost_AndNothingFromAnother()
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		(_, string body) = await GetAsync(client, "/hubs/default/instances").ConfigureAwait(true);
		using IDocument document = await new HtmlParser().ParseDocumentAsync(body, TestContext.Current.CancellationToken).ConfigureAwait(true);

		string[] addresses = [.. document.QuerySelectorAll("link[href], script[src]").Select(static element => element.GetAttribute("href") ?? element.GetAttribute("src")!)];
		// The names carry a fingerprint, so only their start is compared.
		Assert.Contains(addresses, static address => address.StartsWith("_content/Lumeo/css/lumeo.", StringComparison.Ordinal));
		Assert.Contains(addresses, static address => address.StartsWith("_content/GoldBull.Ui.Shell/shell.", StringComparison.Ordinal));
		Assert.All(addresses, static address => Assert.False(
			address.StartsWith("//", StringComparison.Ordinal) || address.StartsWith("http", StringComparison.OrdinalIgnoreCase),
			$"The page links another host: {address}"));
	}

	[Theory]
	[InlineData("_content/GoldBull.Ui/vendor/codemirror/@codemirror/state@6", "text/javascript")]
	[InlineData("_content/GoldBull.Ui/vendor/echarts/echarts.min.js", "text/javascript")]
	[InlineData("_content/Lumeo/css/lumeo.css", "text/css")]
	public async Task TheScriptsAndStylesOfThePages_AreServedByTheHostItself(string path, string contentType)
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheNavigation_ListsTheScreensTheDeploymentServes(bool served)
	{
		FakeWorkflowApiClient fakeClient = new()
		{
			GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
			{
				TaskHub = "default",
				Features = new Dictionary<string, bool>(StringComparer.Ordinal)
				{
					[WorkflowApiFeatureNames.WORKFLOW_QUERY] = served,
					[WorkflowApiFeatureNames.ENTITY_QUERY] = served,
				},
				Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
			}),
		};
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		using HttpClient client = host.CreateClient();

		(_, string body) = await GetAsync(client, "/hubs/default/instances").ConfigureAwait(true);

		Assert.Equal(served, body.Contains("href=\"hubs/default/entities\"", StringComparison.Ordinal));
	}

	[Fact]
	public async Task WithAnIdentityProvider_AnAnonymousRequestIsSentToSignIn()
	{
		using RSA rsa = RSA.Create(2048);
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri authority = identityProvider.StartOnRealKestrelServer(new RsaSecurityKey(rsa) { KeyId = "test-key" }, "https://local-test-idp", "default-api");
			using WorkflowServerFactory factory = new(identityProvider: authority);
			using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
			{
				AllowAutoRedirect = false,
				BaseAddress = new Uri("https://localhost"),
			});

			using HttpResponseMessage response = await client
				.GetAsync(new Uri("/hubs/default/instances", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
			Assert.NotNull(response.Headers.Location);
			Assert.StartsWith(new Uri(authority, "connect/authorize").AbsoluteUri, response.Headers.Location.AbsoluteUri, StringComparison.Ordinal);
		}
	}

	private static async Task<(HttpStatusCode Status, string Body)> GetAsync(HttpClient client, string path)
	{
		using HttpResponseMessage response = await client
			.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static WorkflowInstanceResponse Instance(string instanceId) => new()
	{
		InstanceId = instanceId,
		Name = "Sample",
		Status = "Running",
		CreatedTime = DateTimeOffset.UtcNow,
		LastUpdatedTime = DateTimeOffset.UtcNow,
	};
}
