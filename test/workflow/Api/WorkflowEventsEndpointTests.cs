// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the events streams: the first event is a resync, every signal is on the wire as it is produced and not when the
/// stream ends, a quiet stream carries heartbeats, a store without a change feed answers <c>501</c>, an unknown instance
/// <c>404</c> before anything is streamed, who may follow, and that the feed's enumerator is let go however the stream ends.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowEventsEndpointTests
{
	private const string ISSUER = "https://issuer.test/";
	private const string AUDIENCE = "workflow-api-tests";
	private const string INSTANCE_ROUTE = "/v1/api/default/workflows/order-1/events";
	private const string RESYNC_FRAME = "event: resync\ndata: {}";
	private static readonly TimeSpan _wait = EventStream.Wait;

	[Fact]
	public async Task InstanceStream_BeginsWithResync_AndDeliversEachSignalAsItIsEmitted()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		// Headers only: this returns while the stream is open, which a read of the whole body never would.
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, stream.Response.StatusCode);
		Assert.Equal("text/event-stream", stream.Response.Content.Headers.ContentType?.MediaType);
		Assert.True(stream.Response.Headers.CacheControl?.NoStore);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		store.Emit(Change("order-1", "e-1", WorkflowChangeKind.Checkpointed));
		Assert.Equal(ChangeFrame("order-1", "e-1", "Checkpointed"), await stream.NextFrameAsync().ConfigureAwait(true));

		// Nothing is produced, so nothing may arrive: the second signal is read before it exists, not after the stream ends.
		Task<string?> second = stream.NextFrameOrEndAsync();
		await Task.Delay(150, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.False(second.IsCompleted);

		store.Emit(Change("order-1", "e-1", WorkflowChangeKind.StepClaimed));
		Assert.Equal(ChangeFrame("order-1", "e-1", "StepClaimed"), await second.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal("order-1", Assert.Single(store.Filters).InstanceId);
	}

	[Theory]
	[InlineData(WorkflowChangeKind.Created, "Created")]
	[InlineData(WorkflowChangeKind.Checkpointed, "Checkpointed")]
	[InlineData(WorkflowChangeKind.StepClaimed, "StepClaimed")]
	[InlineData(WorkflowChangeKind.StepCompleted, "StepCompleted")]
	[InlineData(WorkflowChangeKind.StepAbandoned, "StepAbandoned")]
	[InlineData(WorkflowChangeKind.ApprovalResolved, "ApprovalResolved")]
	public async Task EveryKind_IsWrittenByName(WorkflowChangeKind kind, string name)
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		store.Emit(Change("order-1", "e-1", kind));

		Assert.Equal(ChangeFrame("order-1", "e-1", name), await stream.NextFrameAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AResyncFromTheFeed_IsAResyncEvent_WithNoInstance()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		store.Emit(WorkflowChange.Resync);

		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AQuietStream_CarriesHeartbeatComments_ThatAreNoEvents()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EventHeartbeatInterval"] = "00:00:00.050";
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);

		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		// Nothing was emitted, and three heartbeats came regardless.
		Assert.Equal(": keepalive", await stream.NextFrameAsync().ConfigureAwait(true));
		Assert.Equal(": keepalive", await stream.NextFrameAsync().ConfigureAwait(true));
		Assert.Equal(": keepalive", await stream.NextFrameAsync().ConfigureAwait(true));

		// And the stream still delivers: a heartbeat does not abandon the pending read of the feed.
		store.Emit(Change("order-1", "e-1", WorkflowChangeKind.Checkpointed));
		string? frame;
		do
		{
			frame = await stream.NextFrameAsync().ConfigureAwait(true);
		}
		while (frame == ": keepalive");

		Assert.Equal(ChangeFrame("order-1", "e-1", "Checkpointed"), frame);
	}

	[Fact]
	public async Task TheStream_EndsWhenTheCallerGoesAway_AndTheWatchIsDisposed()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);
		Assert.Equal(1, store.ActiveWatches);

		stream.Dispose();

		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(0, store.ActiveWatches);
	}

	[Fact]
	public async Task TheStream_EndsWhenTheApplicationStops_AndTheWatchIsDisposed()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

		// The end of the stream, not an error, and the feed's enumerator is let go.
		Assert.Null(await stream.NextFrameOrEndAsync().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));
		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheStream_EndsWithoutAnError_WhenTheFeedEnds()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		store.End();

		Assert.Null(await stream.NextFrameOrEndAsync().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));
		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task AnInstanceThatDisappears_DoesNotEndAnOpenStream()
	{
		FakeChangeFeedWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using EventStream stream = await EventStream.OpenAsync(http, INSTANCE_ROUTE).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		store.Snapshot = null;
		store.Emit(Change("order-1", "e-1", WorkflowChangeKind.Checkpointed));

		Assert.Equal(ChangeFrame("order-1", "e-1", "Checkpointed"), await stream.NextFrameAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AnUnknownInstance_Is404_BeforeAnythingIsStreamed()
	{
		FakeChangeFeedWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(store, INSTANCE_ROUTE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Filters);
	}

	[Fact]
	public async Task AnUnknownHub_Is404()
	{
		using HttpResponseMessage response = await GetAsync(Store(), "/v1/api/other/workflows/order-1/events").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task AStoreWithoutTheFacet_Is501_AndReportsNoEvents()
	{
		IWorkflowStore store = DispatchProxy.Create<IWorkflowStore, ForwardingStore>();
		((ForwardingStore)(object)store).Target = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store)));
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage events = await http.GetAsync(new Uri(INSTANCE_ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, events.StatusCode);
		Assert.Equal("application/problem+json", events.Content.Headers.ContentType?.MediaType);
		Assert.False(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
	}

	[Fact]
	public async Task AStoreWithTheFacet_ReportsEvents()
	{
		using HttpResponseMessage entrypoint = await GetAsync(Store(), "/v1/api/default").ConfigureAwait(true);

		Assert.True(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_EVENTS, WorkflowApiFeatureNames.WORKFLOW_EVENTS);
		Assert.Equal("workflow.events", WorkflowApiFeatureNames.WORKFLOW_EVENTS);
	}

	[Fact]
	public async Task AStoreWithoutTheFacet_AsThePlainFakeIs_ReportsNoEvents()
	{
		using HttpResponseMessage entrypoint = await GetAsync(new FakeWorkflowStore(), "/v1/api/default").ConfigureAwait(true);

		Assert.False(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.OK)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.LOGS_READ, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.STORE, HttpStatusCode.Forbidden)]
	public async Task TheStream_NeedsTheScopeOfTheReadItStandsFor(string scope, HttpStatusCode expected)
	{
		ArgumentNullException.ThrowIfNull(scope);
		using SecuredApi api = new(Store());
		api.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", api.CreateToken(scope));

		// Headers only, so that an accepted caller is not held by the stream it was let into.
		using HttpResponseMessage response = await api.Http
			.GetAsync(new Uri(INSTANCE_ROUTE, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task TheStream_NeedsACredential()
	{
		using SecuredApi api = new(Store());

		using HttpResponseMessage response = await api.Http
			.GetAsync(new Uri(INSTANCE_ROUTE, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	private static FakeChangeFeedWorkflowStore Store() => new() { Snapshot = Snapshot("order-1") };

	private static WorkflowSnapshot Snapshot(string instanceId) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
		Name = "Order",
		Status = WorkflowStatus.Running,
	};

	private static WorkflowChange Change(string instanceId, string executionId, WorkflowChangeKind kind)
		=> new() { InstanceId = instanceId, ExecutionId = executionId, Kind = kind };

	private static string ChangeFrame(string instanceId, string executionId, string kind)
		=> $"event: change\ndata: {{\"instanceId\":\"{instanceId}\",\"executionId\":\"{executionId}\",\"kind\":\"{kind}\"}}";

	private static async Task<bool> ReadFeatureAsync(HttpResponseMessage entrypoint)
	{
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

		return document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_EVENTS).GetBoolean();
	}

	private static async Task<HttpResponseMessage> GetAsync(IWorkflowStore store, string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton("default", (_, _) => store)));
		using HttpClient http = host.CreateClient();

		return await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Forwards the store itself to <see cref="Target"/>, which hides every facet that object has.</summary>
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class ForwardingStore : DispatchProxy
	{
		public object? Target { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			ArgumentNullException.ThrowIfNull(targetMethod);
			return targetMethod.Invoke(Target, args);
		}
	}

	/// <summary>The API hosted with authorization on and a signing key a test can mint tokens with.</summary>
	private sealed class SecuredApi : IDisposable
	{
		private readonly WorkflowApiFactory _factory;
		private readonly WebApplicationFactory<Program> _host;
		private readonly SecurityKey _signingKey = JwtTestTokenFactory.CreateSigningKey();

		public SecuredApi(FakeChangeFeedWorkflowStore store)
		{
			_factory = new WorkflowApiFactory(WorkflowApiFactory.SecuredSettings());
			_host = _factory.WithStoreAndLocalJwtSigningKey(store, _signingKey, ISSUER, AUDIENCE);
			Http = _host.CreateClient();
		}

		public HttpClient Http { get; }

		public string CreateToken(string scope) => JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, [scope]);

		public void Dispose()
		{
			Http.Dispose();
			_host.Dispose();
			_factory.Dispose();
		}
	}
}
