// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the store plane's change stream, <c>GET /store/changes</c>, which an HTTP store follows changes with: the stream
/// of the hub, or of one instance that need not exist, in the frames of the control plane's stream; a worker's key with the
/// store scope alone is enough, and no other scope, and no bearer token, is.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowStoreChangesEndpointTests
{
	private const string ROUTE = "/v1/api/default/store/changes";
	private const string API_KEY = "worker-key";
	private const string RESYNC_FRAME = "event: resync\ndata: {}";
	private static readonly TimeSpan _wait = EventStream.Wait;

	[Fact]
	public async Task Stream_BeginsWithResync_AndDeliversEachSignalAsItIsEmitted()
	{
		FakeChangeFeedWorkflowStore store = new();
		using WorkflowApiFactory factory = new(Settings(WorkflowApiPolicies.STORE));
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = KeyedClient(host);

		using EventStream stream = await EventStream.OpenAsync(http, ROUTE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, stream.Response.StatusCode);
		Assert.Equal("text/event-stream", stream.Response.Content.Headers.ContentType?.MediaType);
		Assert.True(stream.Response.Headers.CacheControl?.NoStore);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		// The hub's stream: no instance is asked for, and every one's changes arrive, each when it is emitted.
		store.Emit(Change("order-1", "e-1", WorkflowChangeKind.Created));
		Assert.Equal(ChangeFrame("order-1", "e-1", "Created"), await stream.NextFrameAsync().ConfigureAwait(true));

		Task<string?> second = stream.NextFrameOrEndAsync();
		await Task.Delay(150, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.False(second.IsCompleted);

		store.Emit(Change("order-2", "e-2", WorkflowChangeKind.StepCompleted));
		Assert.Equal(ChangeFrame("order-2", "e-2", "StepCompleted"), await second.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(Assert.Single(store.Filters).InstanceId);
	}

	[Fact]
	public async Task Stream_NamingAnInstance_FollowsItBeforeItExists()
	{
		// The store knows no such instance, and nothing asks it to: a watch may begin before the instance does.
		FakeChangeFeedWorkflowStore store = new();
		using WorkflowApiFactory factory = new(Settings(WorkflowApiPolicies.STORE));
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = KeyedClient(host);
		using EventStream stream = await EventStream.OpenAsync(http, ROUTE + "?instanceId=later").ConfigureAwait(true);

		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));
		store.Emit(Change("later", "e-1", WorkflowChangeKind.Created));

		Assert.Equal(ChangeFrame("later", "e-1", "Created"), await stream.NextFrameAsync().ConfigureAwait(true));
		Assert.Equal("later", Assert.Single(store.Filters).InstanceId);
	}

	[Fact]
	public async Task Stream_NamingABlankInstance_Is400()
	{
		using HttpResponseMessage response = await GetAsync(new FakeChangeFeedWorkflowStore(), ROUTE + "?instanceId=%20").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task AQuietStream_CarriesHeartbeatComments_AsTheControlPlanesDoes()
	{
		Dictionary<string, string?> settings = Settings(WorkflowApiPolicies.STORE);
		settings["WorkflowApi:EventHeartbeatInterval"] = "00:00:00.050";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeChangeFeedWorkflowStore());
		using HttpClient http = KeyedClient(host);
		using EventStream stream = await EventStream.OpenAsync(http, ROUTE).ConfigureAwait(true);

		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));
		Assert.Equal(": keepalive", await stream.NextFrameAsync().ConfigureAwait(true));
		Assert.Equal(": keepalive", await stream.NextFrameAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task TheStream_EndsWhenTheCallerGoesAway_AndTheWatchIsDisposed()
	{
		FakeChangeFeedWorkflowStore store = new();
		using WorkflowApiFactory factory = new(Settings(WorkflowApiPolicies.STORE));
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = KeyedClient(host);
		using EventStream stream = await EventStream.OpenAsync(http, ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		stream.Dispose();

		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(0, store.ActiveWatches);
	}

	[Fact]
	public async Task AStoreWithoutTheFacet_Is501_AsAProblem()
	{
		using HttpResponseMessage response = await GetAsync(new FakeWorkflowStore(), ROUTE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task AnUnknownHub_Is404()
	{
		using HttpResponseMessage response = await GetAsync(new FakeChangeFeedWorkflowStore(), "/v1/api/other/store/changes").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.STORE, HttpStatusCode.OK)]
	[InlineData(WorkflowApiPolicies.STORE + " " + WorkflowApiPolicies.WORKFLOWS_LIST, HttpStatusCode.OK)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST + " " + WorkflowApiPolicies.WORKFLOWS_READ + " " + WorkflowApiPolicies.LOGS_READ, HttpStatusCode.Forbidden)]
	public async Task TheStream_NeedsTheStoreScope_AndNoOther(string scopes, HttpStatusCode expected)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		using WorkflowApiFactory factory = new(Settings(scopes));
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeChangeFeedWorkflowStore());
		using HttpClient http = KeyedClient(host);

		// Headers only, so that an accepted caller is not held by the stream it was let into.
		using HttpResponseMessage response = await http
			.GetAsync(new Uri(ROUTE, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task TheStream_WithoutACredential_Is401()
	{
		using WorkflowApiFactory factory = new(Settings(WorkflowApiPolicies.STORE));
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeChangeFeedWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.GetAsync(new Uri(ROUTE, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	public async Task TheStream_RefusesAValidJwtBearerToken_EvenCarryingTheStoreAndTheListScopes()
	{
		// The plane is API-key-only, as for every route here: a token that satisfies the control plane's policies is no way in.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.STORE, WorkflowApiPolicies.WORKFLOWS_LIST, WorkflowApiPolicies.WORKFLOWS_READ]);

		using WorkflowApiFactory factory = new(Settings(WorkflowApiPolicies.STORE));
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(new FakeChangeFeedWorkflowStore(), signingKey, Issuer, Audience);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await http
			.GetAsync(new Uri(ROUTE, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	/// <summary>Settings of a secured host that maps the store plane and knows one API key with the given scopes.</summary>
	private static Dictionary<string, string?> Settings(string scopes)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = API_KEY;
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = scopes;
		return settings;
	}

	private static HttpClient KeyedClient(WebApplicationFactory<Program> host)
	{
		HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", API_KEY);
		return http;
	}

	private static async Task<HttpResponseMessage> GetAsync(IWorkflowStore store, string path)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton("default", (_, _) => store)));
		using HttpClient http = host.CreateClient();

		return await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static WorkflowChange Change(string instanceId, string executionId, WorkflowChangeKind kind)
		=> new() { InstanceId = instanceId, ExecutionId = executionId, Kind = kind };

	private static string ChangeFrame(string instanceId, string executionId, string kind)
		=> $"event: change\ndata: {{\"instanceId\":\"{instanceId}\",\"executionId\":\"{executionId}\",\"kind\":\"{kind}\"}}";
}
