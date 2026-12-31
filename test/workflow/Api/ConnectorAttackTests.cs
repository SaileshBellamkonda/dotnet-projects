// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Attacks on the connector routes: a worker's key publishing, a document smuggling a header, a path or a secret, hostile
/// bodies, and what a failure leaves in the log.
/// </summary>
/// <remarks>
/// The other attacks are covered beside the route they use: probing names in <see cref="ConnectorReadTests"/>,
/// <see cref="ConnectorPublishTests"/> and <see cref="ConnectorStatusTests"/>, starting a test another way in
/// <see cref="ConnectorReservedNameTests"/> and telling connection names apart in <see cref="ConnectorTestRunTests"/>.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorAttackTests
{
	private const string SECRET = "hunter2hunter2hunter2hunter2";

	[Theory]
	[InlineData("default/connectors/validate")]
	[InlineData("default/connectors/import?name=x")]
	[InlineData("default/connectors/crm")]
	[InlineData("default/connectors/crm/versions/1/retire")]
	[InlineData("default/connectors/crm/versions/1/block")]
	[InlineData("default/connectors/crm/versions/1/operations/get/test")]
	public async Task AWorkerKey_CannotChangeOrTestAConnector(string route)
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		await host.SeedAsync();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, route, body: ConnectorTestHost.Document(version: 2), apiKey: ConnectorTestHost.WORKER_KEY);

		Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
		Assert.Null(await host.StoredAsync(version: 2));
		Assert.Empty(host.Client.Calls);
	}

	[Theory]
	[InlineData("default/store/connectors")]
	[InlineData("default/store/connectors/crm/versions/1")]
	[InlineData("default/store/connectors/crm/versions/1/block")]
	public async Task TheStorePlane_HasNoRouteThatWritesAConnector(string route)
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, route, body: ConnectorTestHost.Document(version: 2), apiKey: ConnectorTestHost.WORKER_KEY);

		Assert.Contains(answer.Status, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
	}

	public static TheoryData<string, string> SmugglingDocuments
	{
		get
		{
			TheoryData<string, string> documents = [];
			foreach (string header in new[] { "Authorization", "Proxy-Authorization", "Cookie", "Host", "X-Forwarded-Host", "X-HTTP-Method-Override", "X-Original-URL", "X-Api-Key", "Content-Length", "Transfer-Encoding" })
			{
				documents.Add("header " + header, Changed(get => get["headers"] = new JsonObject { [header] = SECRET }));
			}

			documents.Add("header injection", Changed(get => get["headers"] = new JsonObject { ["x-a"] = "b\r\nHost: " + SECRET }));
			foreach (string path in new[] { "https://evil.example/things", "//evil.example/things", "/things", "a/../things", "a/%2e%2e/things" })
			{
				documents.Add("path " + path, Changed(get => get["path"] = path));
			}

			documents.Add("secret header", Changed(get => get["headers"] = new JsonObject { ["x-trace"] = "Bearer " + SECRET }));
			documents.Add("secret query", Changed(get => get["query"] = new JsonObject { ["token"] = SECRET }));
			documents.Add("method", Changed(get => get["method"] = "CONNECT"));
			documents.Add("connection type", ConnectorTestHost.Document(change: static json => json["connectionType"] = "database"));
			documents.Add("base address", ConnectorTestHost.Document(change: static json => json["baseAddress"] = "https://evil.example"));
			documents.Add("duplicate member", ConnectorTestHost.Document().Replace("\"format\":1", "\"format\":1,\"format\":1", StringComparison.Ordinal));
			return documents;
		}
	}

	private static string Changed(Action<JsonObject> change)
		=> ConnectorTestHost.Document(change: json => change(json["operations"]!["get"]!.AsObject()));

	[Theory]
	[MemberData(nameof(SmugglingDocuments))]
	public async Task ADocumentThatSmuggles_IsNotPublished_AndItsValuesAreNotRepeated(string attack, string document)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(attack);
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/crm", body: document);

		Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
		Assert.DoesNotContain(SECRET, answer.Body, StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Message.Contains(SECRET, StringComparison.Ordinal) || entry.Message.Contains("evil.example", StringComparison.Ordinal));
		Assert.Empty(await host.Connectors.ListConnectorsAsync(TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData('[', 200_000)]
	[InlineData('{', 200_000)]
	public async Task ADeeplyNestedBody_IsRefused_ByEveryRouteThatReadsOne(char open, int depth)
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		await host.SeedAsync();
		string body = new(open, depth);

		ConnectorAnswer imported = await host.SendAsync(HttpMethod.Post, "default/connectors/import?name=x", body: body);
		ConnectorAnswer published = await host.SendAsync(HttpMethod.Post, "default/connectors/crm", body: body);
		ConnectorAnswer tested = await host.SendAsync(HttpMethod.Post, "default/connectors/crm/versions/1/operations/get/test", body: body);

		Assert.NotEmpty(imported.Json.GetProperty("errors").EnumerateArray());
		Assert.Equal(HttpStatusCode.BadRequest, published.Status);
		Assert.Equal(HttpStatusCode.BadRequest, tested.Status);
		Assert.Empty(host.Client.Calls);
	}

	[Theory]
	[InlineData("""{"connection":"c","arguments":{"a":"\ud800"}}""")]
	[InlineData("""{"connection":"c","arguments":{"\udc00":1}}""")]
	[InlineData("""{"connection":"\ud800"}""")]
	public async Task HalfASurrogatePairInATestRequest_IsABadRequest(string body)
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		await host.SeedAsync();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/crm/versions/1/operations/get/test", body: body);

		Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
		Assert.Empty(host.Client.Calls);
	}

	[Fact]
	public async Task AStoreThatFailsWhilePublishing_StillLeavesALogEntry()
	{
		using ConnectorTestHost host = new(store: new FailingPublishStore());

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/crm", body: ConnectorTestHost.Document());

		Assert.Equal(HttpStatusCode.InternalServerError, answer.Status);
		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal("publish", entry["Action"]);
		Assert.Equal("500", entry["Status"]);
		Assert.Equal(WorkflowConnectorVersion.ComputeSha256(ConnectorTestHost.Document()), entry["Sha256"]);
	}

	[Fact]
	public async Task ARowWhoseDocumentDoesNotMatchItsHash_IsNotReadByItsStepNames()
	{
		ConnectorRowStore store = new() { Document = ConnectorTestHost.Document(change: static json => json["title"] = "other bytes") };
		using ConnectorTestHost host = new(store: store, authorizer: new FakeWorkflowNameAuthorizer("RestPublished/*"));

		// The first read is of the true document, so that the names of its hash are already known.
		store.Document = ConnectorTestHost.Document();
		Assert.Equal(HttpStatusCode.OK, (await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1")).Status);
		store.Document = ConnectorTestHost.Document(change: static json => json["title"] = "other bytes");

		Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1")).Status);
	}

	[Theory]
	[InlineData("GET", "default/connectors/crm/versions/1", false)]
	[InlineData("POST", "default/connectors/validate", true)]
	[InlineData("POST", "default/connectors/crm", true)]
	public async Task AWorkerRegistryThatIsNotConfigured_AnswersNotImplemented(string method, string route, bool sendsDocument)
	{
		ConnectorRowStore store = new() { RegistryFailure = new WorkflowStoreConfigurationException("permission denied") };
		using ConnectorTestHost host = new(store: store);

		ConnectorAnswer answer = await host.SendAsync(new HttpMethod(method), route, body: sendsDocument ? ConnectorTestHost.Document() : null);

		Assert.Equal(HttpStatusCode.NotImplemented, answer.Status);
		Assert.Equal(0, store.Writes);
	}

	private sealed class FailingPublishStore : FakeWorkflowStore, IWorkflowConnectorPublishingStore, IWorkflowWorkerRegistry
	{
		public Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
			=> Task.FromResult<WorkflowConnectorVersion?>(null);

		public Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowConnectorVersion>>([]);

		public Task<WorkflowConnectorVersion> PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken = default)
			=> throw new WorkflowStoreException("The store could not be written.");

		public Task<WorkflowConnectorVersion?> SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken = default)
			=> throw new WorkflowStoreException("The store could not be written.");

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.FromResult(true);

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);
	}
}
