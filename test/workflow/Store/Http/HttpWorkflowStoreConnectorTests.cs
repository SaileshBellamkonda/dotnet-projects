// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The connector reads of <see cref="HttpWorkflowStore"/> against a fake client. A refused access and a server or store
/// that has no such thing are final, told by <see cref="WorkflowStoreConfigurationException"/> or by
/// <see langword="null"/>; every other failure is worth another attempt, told by
/// <see cref="TransientWorkflowStoreException"/>. A worker that runs a published step decides by these.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "The HttpClient and HttpResponseMessage pass to the store and the ApiResponse, and live for one test.")]
public sealed class HttpWorkflowStoreConnectorTests
{
	private const string CONNECTOR_NOT_FOUND = "urn:goldbull:workflow:connector-not-found";

	private const string HUB_NOT_FOUND = "urn:goldbull:workflow:hub-not-found";

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, null, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.Forbidden, null, typeof(WorkflowStoreConfigurationException))]
	// A server without the routes or without the hub, and a hub deleted since, which every member tells the same way.
	[InlineData(HttpStatusCode.NotFound, null, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.NotFound, HUB_NOT_FOUND, typeof(HubNotFoundException))]
	// A store without the facet.
	[InlineData(HttpStatusCode.NotImplemented, null, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.BadRequest, null, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.RequestTimeout, null, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.TooManyRequests, null, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.InternalServerError, null, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.BadGateway, null, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, null, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusedRead_ThrowsTheFinalOrTheTransientException(HttpStatusCode statusCode, string? problemType, Type expected)
	{
		FakeWorkflowStoreApiClient client = new()
		{
			ConnectorResponse = await RefusedAsync<WorkflowConnectorVersion>(statusCode, problemType).ConfigureAwait(true),
			ConnectorListResponse = await RefusedAsync<IReadOnlyList<WorkflowConnectorVersion>>(statusCode, problemType).ConfigureAwait(true),
		};
		HttpWorkflowStore store = Store(client);
		await using ConfiguredAsyncDisposable storeRelease = store.ConfigureAwait(true);

		WorkflowStoreException get = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.GetConnectorAsync("crm", 1, cancellationToken: TestContext.Current.CancellationToken)).ConfigureAwait(true);
		WorkflowStoreException list = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.ListConnectorsAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expected, get);
		Assert.IsType(expected, list);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnknownVersion_ReadsAsNull()
	{
		FakeWorkflowStoreApiClient client = new()
		{
			ConnectorResponse = await RefusedAsync<WorkflowConnectorVersion>(HttpStatusCode.NotFound, CONNECTOR_NOT_FOUND).ConfigureAwait(true),
		};
		HttpWorkflowStore store = Store(client);
		await using ConfiguredAsyncDisposable storeRelease = store.ConfigureAwait(true);

		Assert.Null(await store.GetConnectorAsync("crm", 1, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFailedTransport_IsTransient(bool timedOut)
	{
		FakeWorkflowStoreApiClient client = new()
		{
			ConnectorFailure = timedOut ? new TaskCanceledException() : new HttpRequestException("no route"),
		};
		HttpWorkflowStore store = Store(client);
		await using ConfiguredAsyncDisposable storeRelease = store.ConfigureAwait(true);

		await Assert.ThrowsAsync<TransientWorkflowStoreException>(
			() => store.GetConnectorAsync("crm", 1, cancellationToken: TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<TransientWorkflowStoreException>(
			() => store.ListConnectorsAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	// Nothing is sent for a name no connector can have, such as one that would change the path of the request.
	[Theory]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a%2Fb")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANameNoConnectorCanHave_ReadsAsNull_WithoutARequest(string name)
	{
		FakeWorkflowStoreApiClient client = new() { ConnectorFailure = new InvalidOperationException("A request was sent.") };
		HttpWorkflowStore store = Store(client);
		await using ConfiguredAsyncDisposable storeRelease = store.ConfigureAwait(true);

		Assert.Null(await store.GetConnectorAsync(name, 1, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	// A worker's credential reaches this store, so nothing of it may write a connector.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHttpStore_ReadsConnectors_AndCannotPublishThem()
	{
		Assert.True(typeof(IWorkflowConnectorStore).IsAssignableFrom(typeof(HttpWorkflowStore)));
		Assert.False(typeof(IWorkflowConnectorPublishingStore).IsAssignableFrom(typeof(HttpWorkflowStore)));
	}

	private static HttpWorkflowStore Store(FakeWorkflowStoreApiClient client)
		=> new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

	private static async Task<ApiResponse<T>> RefusedAsync<T>(HttpStatusCode statusCode, string? problemType)
		where T : class
	{
		HttpRequestMessage request = new(HttpMethod.Get, new Uri("http://store.test/v1/api/default/store/connectors"));
		HttpResponseMessage response = new(statusCode)
		{
			RequestMessage = request,
			Content = new StringContent(problemType is null ? "" : $$"""{"type":"{{problemType}}"}""", Encoding.UTF8, "application/problem+json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Get, response, settings).ConfigureAwait(false);
		return new ApiResponse<T>(response, null, settings, error);
	}
}
