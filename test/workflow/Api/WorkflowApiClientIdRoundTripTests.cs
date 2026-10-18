// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Server.Kestrel.Core;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// An instance id reaches the store exactly as the client was given it, whatever characters it holds, over HTTP/1.1 and
/// HTTP/2, on both planes; an entity name or key does so when it follows <see cref="InstanceIdRule"/>, and is refused
/// before the store otherwise.
/// </summary>
/// <remarks>
/// Every test here runs on a real Kestrel socket and asserts that each request reached the server with a raw target:
/// the in-memory test server sets none, so a test of an encoded slash on it would pass without testing anything.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiClientIdRoundTripTests
{
	private static readonly string _long = string.Concat(Enumerable.Repeat("ab/", 500));

	// The pair "a/b" and the literal "a%2Fb" is the point: the router hands both to a handler as the same text, so
	// only the raw request target tells them apart.
	private static readonly string[] _ids =
	[
		"orders/2026/7", "order.2026.001", "a b", "a%b", "a?b", "a#b", "@c@k/x", "a%2Fb", "a/b",
		"/lead", "trail/", "a//b", "a%41b", "a%2fb", "é/ü", "a\\b", "x/executions", _long,
	];

	private static readonly string[] _keys =
	[
		"a/b", "a.b", "a b", "a%b", "a?b", "a#b", "a@b", "a%2Fb",
		"backlog/x", "/lead", "trail/", "a//b", "a%41b", "a%2fb", "é/ü", "a\\b", _long,
		"é", "a:b", "Заказ", "a_b-c",

		// The longest key that keeps the composed id "@counter@..." at 255 characters, and the one past it.
		new string('k', 246), new string('k', 247),
	];

	[Theory]
	[InlineData("h2")]
	[InlineData("http1.1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryIdAndKey_ReachesTheStoreAsTheClientWasGivenIt(string protocol)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		FakeWorkflowClient fakeClient = new();
		using KestrelApiFactory factory = new(store, fakeClient, ProtocolsOf(protocol));
		using HttpClient http = CreateClient(factory.Start(), protocol);
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		List<string> failures = [];

		foreach (string id in _ids)
		{
			await ExpectAsync(store, failures, $"GetWorkflow {Show(id)}", "state", id, () => api.GetWorkflowAsync("default", id, cancellationToken)).ConfigureAwait(true);
			await ExpectAsync(store, failures, $"GetWorkflowPending {Show(id)}", "state", id, () => api.GetWorkflowPendingAsync("default", id, cancellationToken)).ConfigureAwait(true);
			await ExpectAsync(store, failures, $"ListWorkflowExecutions {Show(id)}", "executions", id, () => api.ListWorkflowExecutionsAsync("default", id, cancellationToken)).ConfigureAwait(true);
			await ExpectAsync(store, failures, $"GetWorkflowHistory {Show(id)}", "history", id, () => api.GetWorkflowHistoryAsync("default", id, "e1", cancellationToken)).ConfigureAwait(true);
			await ExpectAsync(store, failures, $"GetWorkflowHistoryEvent {Show(id)}", "history", id, () => api.GetWorkflowHistoryEventAsync("default", id, "e1", 3, cancellationToken)).ConfigureAwait(true);

			// The store plane: the route a worker's HTTP store reads an instance's state through. The client puts the id
			// there with the same escaping, which is what the address below is.
			string escaped = Uri.EscapeDataString(id);
			await ExpectStoreRouteAsync(store, failures, http, $"store state {Show(id)}", $"/v1/api/default/store/state/{escaped}", "state", id, cancellationToken).ConfigureAwait(true);
			await ExpectStoreRouteAsync(store, failures, http, $"store executions {Show(id)}", $"/v1/api/default/store/state/{escaped}/executions", "executions", id, cancellationToken).ConfigureAwait(true);
			await ExpectStoreRouteAsync(store, failures, http, $"store history {Show(id)}", $"/v1/api/default/store/state/{escaped}/executions/e1/history", "history", id, cancellationToken).ConfigureAwait(true);
		}

		foreach (string key in _keys)
		{
			if (InstanceIdRule.TryValidate($"@counter@{key}", nameof(key), out _))
			{
				await ExpectAsync(store, failures, $"GetEntity {Show(key)}", "entity", "@counter@" + key, () => api.GetEntityAsync("default", "counter", key, includeState: null, cancellationToken)).ConfigureAwait(true);
				await ExpectSignalAsync(fakeClient, failures, $"SignalEntity {Show(key)}", "counter", key, () => api.SignalEntityAsync("default", "counter", key, Add(), cancellationToken)).ConfigureAwait(true);
			}
			else
			{
				await ExpectRefusedAsync(store, fakeClient, failures, $"GetEntity {Show(key)}", () => api.GetEntityAsync("default", "counter", key, includeState: null, cancellationToken)).ConfigureAwait(true);
				await ExpectRefusedAsync(store, fakeClient, failures, $"SignalEntity {Show(key)}", () => api.SignalEntityAsync("default", "counter", key, Add(), cancellationToken)).ConfigureAwait(true);
			}
		}

		// An entity name is one route segment, and a slash in it is outside the rule.
		await ExpectRefusedAsync(store, fakeClient, failures, "GetEntity named 'my/name'", () => api.GetEntityAsync("default", "my/name", "k", includeState: null, cancellationToken)).ConfigureAwait(true);
		await ExpectRefusedAsync(store, fakeClient, failures, "SignalEntity named 'my/name'", () => api.SignalEntityAsync("default", "my/name", "k", Add(), cancellationToken)).ConfigureAwait(true);

		Assert.True(failures.Count == 0, $"{failures.Count} of the cases reached the store as something else:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", failures)}");
		AssertEveryRequestHadARawTarget(factory, expectedProtocol: protocol == "h2" ? "HTTP/2" : "HTTP/1.1");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnId_ReachesTheStoreAsGiven_WhenTheHostServesBelowAPathBase()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		FakeWorkflowClient fakeClient = new();
		using KestrelApiFactory factory = new(store, fakeClient, HttpProtocols.Http1, pathBase: "/gateway/api");
		using HttpClient http = CreateClient(new Uri(factory.Start(), "gateway/api/"), "http1.1");
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		List<string> failures = [];

		foreach (string id in new[] { "orders/2026/7", "a%2Fb", "a/b", "trail/" })
		{
			await ExpectAsync(store, failures, $"GetWorkflow {Show(id)}", "state", id, () => api.GetWorkflowAsync("default", id, cancellationToken)).ConfigureAwait(true);
			await ExpectAsync(store, failures, $"GetWorkflowPending {Show(id)}", "state", id, () => api.GetWorkflowPendingAsync("default", id, cancellationToken)).ConfigureAwait(true);
		}

		await ExpectAsync(store, failures, "GetEntity 'a:b'", "entity", "@counter@a:b", () => api.GetEntityAsync("default", "counter", "a:b", includeState: null, cancellationToken)).ConfigureAwait(true);
		await ExpectRefusedAsync(store, fakeClient, failures, "GetEntity 'a/b'", () => api.GetEntityAsync("default", "counter", "a/b", includeState: null, cancellationToken)).ConfigureAwait(true);

		Assert.True(failures.Count == 0, $"{failures.Count} of the cases reached the store as something else:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", failures)}");
		AssertEveryRequestHadARawTarget(factory, expectedProtocol: "HTTP/1.1");
		Assert.All(factory.Requests, request => Assert.StartsWith("/gateway/api/v1/api/", request.RawTarget, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("h2", "/v1/api/default/workflows/x/../a%2Fb")]
	[InlineData("h2", "/v1/api/default/workflows/./a%2Fb")]
	[InlineData("h2", "/v1/api/default/workflows/x/%2E%2E/a%2Fb")]
	[InlineData("http1.1", "/v1/api/default/workflows/x/../a%2Fb")]
	[InlineData("http1.1", "/v1/api/default/workflows/./a%2Fb")]
	[InlineData("http1.1", "/v1/api/default/workflows/x/%2E%2E/a%2Fb")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARawPathKestrelHadToNormalize_IsRefused_AndNeverReadAsAnotherId(string protocol, string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), ProtocolsOf(protocol));
		using HttpClient http = CreateClient(factory.Start(), protocol);

		// Sent as written: left to itself the client would remove the dot segment before the request ever left.
		Uri target = new($"{http.BaseAddress}{path.TrimStart('/')}", new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
		using HttpResponseMessage response = await http.GetAsync(target, cancellationToken).ConfigureAwait(true);

		// Kestrel read the path as /workflows/a%2Fb: the id the router would hand over is the literal "a%2Fb", which is
		// not what the raw target says and not an id anyone sent.
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Calls);
		AssertEveryRequestHadARawTarget(factory, expectedProtocol: protocol == "h2" ? "HTTP/2" : "HTTP/1.1");
		Assert.Contains(factory.Requests, request => request.RawTarget == path);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARawPathWithAnEncodedSlashAndNoDotSegment_IsReadWhole()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);
		using HttpClient http = CreateClient(factory.Start(), "http1.1");

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default/workflows/a%2Fb", UriKind.Relative), cancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		(string Kind, string Id) call = Assert.Single(store.Calls);
		Assert.Equal("state", call.Kind);
		Assert.Equal("a/b", call.Id);
		AssertEveryRequestHadARawTarget(factory, expectedProtocol: "HTTP/1.1");
	}

	[Theory]
	[InlineData("h2")]
	[InlineData("http1.1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEntityKeyOfSeveralRawSegments_IsRefusedOnceItIsDecodedAndJoined(string protocol)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), ProtocolsOf(protocol));
		using HttpClient http = CreateClient(factory.Start(), protocol);

		// What a caller that does not encode the slashes sends, with an encoded slash and a literal one among them. The
		// key is decoded one segment at a time and joined, and what that gives holds slashes and a percent sign, so it
		// is refused before the store.
		using HttpResponseMessage whole = await http.GetAsync(new Uri("/v1/api/default/entities/counter/a/b%2Fc/d%252Fe", UriKind.Relative), cancellationToken).ConfigureAwait(true);

		Assert.Empty(store.Calls);
		Assert.Equal(HttpStatusCode.BadRequest, whole.StatusCode);
		Assert.Contains("entityKey", await whole.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(true), StringComparison.Ordinal);

		// A name with an encoded slash and no key at all: whatever the answer, never another entity.
		store.Reset();
		using HttpResponseMessage nameOnly = await http.GetAsync(new Uri("/v1/api/default/entities/a%2Fb", UriKind.Relative), cancellationToken).ConfigureAwait(true);

		Assert.True((int)nameOnly.StatusCode < 500, $"The answer was {(int)nameOnly.StatusCode}.");
		Assert.All(store.Calls, static call => Assert.Equal("@a/b@", call.Id));
		AssertEveryRequestHadARawTarget(factory, expectedProtocol: protocol == "h2" ? "HTTP/2" : "HTTP/1.1");
	}

	private static HttpProtocols ProtocolsOf(string protocol) => protocol == "h2" ? HttpProtocols.Http2 : HttpProtocols.Http1;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns its handler and disposes it with itself.")]
	private static HttpClient CreateClient(Uri baseAddress, string protocol)
		=> new(new ProtocolHandler(protocol == "h2" ? HttpVersion.Version20 : HttpVersion.Version11)) { BaseAddress = baseAddress };

	private static SignalEntityRequest Add() => new() { Operation = "add", Input = JsonSerializer.SerializeToElement(1) };

	private static void AssertEveryRequestHadARawTarget(KestrelApiFactory factory, string expectedProtocol)
	{
		IReadOnlyList<(string Protocol, string RawTarget)> requests = factory.Requests;

		Assert.NotEmpty(requests);

		// The precondition of every assertion above: with no raw target the policy has nothing to read, and a result
		// that looks right would only mean the router's value happened to be right.
		Assert.All(requests, request => Assert.False(string.IsNullOrEmpty(request.RawTarget), $"A {request.Protocol} request reached the server with no raw target."));
		Assert.All(requests, request => Assert.Equal(expectedProtocol, request.Protocol));
	}

	private static async Task ExpectAsync<T>(IdRecordingWorkflowStore store, List<string> failures, string operation, string kind, string expectedId, Func<Task<ApiResponse<T>>> send)
	{
		store.Reset();
		using ApiResponse<T> response = await send().ConfigureAwait(true);
		Expect(store, failures, operation, kind, expectedId, response.RequestMessage?.RequestUri?.PathAndQuery);
	}

	private static async Task ExpectRefusedAsync<T>(IdRecordingWorkflowStore store, FakeWorkflowClient client, List<string> failures, string operation, Func<Task<ApiResponse<T>>> send)
	{
		store.Reset();
		client.Calls.Clear();
		using ApiResponse<T> response = await send().ConfigureAwait(true);

		if (response.StatusCode != HttpStatusCode.BadRequest || store.Calls.Count != 0 || client.Calls.Count != 0)
		{
			failures.Add($"{operation}: expected a 400 and no call, got {(int?)response.StatusCode}, the store saw {store.Calls.Count} and the workflow client {client.Calls.Count} (wire {Show(response.RequestMessage?.RequestUri?.PathAndQuery ?? "<none>")})");
		}
	}

	private static async Task ExpectStoreRouteAsync(IdRecordingWorkflowStore store, List<string> failures, HttpClient http, string operation, string path, string kind, string expectedId, CancellationToken cancellationToken)
	{
		store.Reset();
		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(true);
		Expect(store, failures, operation, kind, expectedId, response.RequestMessage?.RequestUri?.PathAndQuery);
	}

	private static void Expect(IdRecordingWorkflowStore store, List<string> failures, string operation, string kind, string expectedId, string? wire)
	{
		IReadOnlyList<(string Kind, string Id)> calls = store.Calls;

		if (calls.Count > 0 && calls.Any(call => call.Kind == kind) && calls.All(call => string.Equals(call.Id, expectedId, StringComparison.Ordinal)))
		{
			return;
		}

		failures.Add($"{operation}: expected {kind} {Show(expectedId)}, the store saw [{string.Join(", ", calls.Select(call => $"{call.Kind} {Show(call.Id)}"))}] (wire {Show(wire ?? "<none>")})");
	}

	private static async Task ExpectSignalAsync(FakeWorkflowClient client, List<string> failures, string operation, string entityName, string key, Func<Task<ApiResponse<string>>> send)
	{
		client.Calls.Clear();
		using ApiResponse<string> response = await send().ConfigureAwait(true);
		string expected = $"signal:add:@{entityName}@{key}:1:<null>";

		if (client.Calls.Count != 1 || !string.Equals(client.Calls[0], expected, StringComparison.Ordinal))
		{
			failures.Add($"{operation}: expected [{Show(expected)}], the workflow client saw [{string.Join(", ", client.Calls.Select(Show))}] (wire {Show(response.RequestMessage?.RequestUri?.PathAndQuery ?? "<none>")})");
		}
	}

	private static string Show(string value) => value.Length > 60 ? $"{value[..20]}..(length {value.Length})" : $"'{value}'";

	/// <summary>Sends every request over the one HTTP version the test names, and fails a request that would fall back to another.</summary>
	private sealed class ProtocolHandler : DelegatingHandler
	{
		private readonly Version _version;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The delegating handler owns its inner handler and disposes it with itself.")]
		public ProtocolHandler(Version version)
			: base(new SocketsHttpHandler())
		{
			_version = version;
		}

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			request.Version = _version;
			request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
			return base.SendAsync(request, cancellationToken);
		}
	}
}
