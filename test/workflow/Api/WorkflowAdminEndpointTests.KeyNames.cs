// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Api.Client;
using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowAdminEndpointTests
{
	private const string KEY_ROUTE = "/v1/api/default/admin/keys";

	private static async Task<(HttpResponseMessage Response, T Store)> CreateKeyAsync<T>(T apiKeyStore, string json)
		where T : class, IWorkflowApiKeyStore
	{
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(new FakeWorkflowStore(), apiKeyStore);
		using HttpClient http = host.CreateClient();
		using StringContent content = new(json, System.Text.Encoding.UTF8, "application/json");

		HttpResponseMessage response = await http.PostAsync(new Uri(KEY_ROUTE, UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return (response, apiKeyStore);
	}

	[Theory]
	[InlineData("""{"name":"k","scopes":"workflows.read"}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":null}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["*"]}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_OmittedOrStarNames_TakesTheOldPath_AndTheKeyIsUnrestricted(string json)
	{
		FakeRecordingNamedApiKeyStore store = new();

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, json).ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		(string _, string _, string _, IReadOnlyList<string>? names) = Assert.Single(store.Creations);
		Assert.Null(names);
		ApiKeyCreated? body = await response.Content.ReadFromJsonAsync<ApiKeyCreated>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["*"], body!.WorkflowNames);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_RestrictedNames_AreGivenToTheStoreExactlyAsSent_AndEchoedFromTheStore()
	{
		FakeRecordingNamedApiKeyStore store = new();

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, """{"name":"k","scopes":"workflows.read","workflowNames":["Orders*"," pay? ","Orders*"]}""").ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		(string _, string _, string scopes, IReadOnlyList<string>? names) = Assert.Single(store.Creations);
		Assert.Equal("workflows.read", scopes);
		Assert.Equal(["Orders*", " pay? ", "Orders*"], names);
		ApiKeyCreated? body = await response.Content.ReadFromJsonAsync<ApiKeyCreated>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["Orders*", " pay? ", "Orders*"], body!.WorkflowNames);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_AStoreThatIgnoredTheNames_IsVisibleInTheResponse()
	{
		FakeRecordingNamedApiKeyStore store = new() { StoredNames = ["*"] };

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, """{"name":"k","scopes":"workflows.read","workflowNames":["Orders*"]}""").ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		ApiKeyCreated? body = await response.Content.ReadFromJsonAsync<ApiKeyCreated>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["*"], body!.WorkflowNames);
	}

	[Theory]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":[]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["Orders",""]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["Orders","  "]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["Orders",null]}""")]
	[InlineData("""{"name":"k","scopes":"workflow.store","workflowNames":["Orders"]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read workflow.admin","workflowNames":["Orders"]}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_AnInvalidRestrictedRequest_Is400_AndTheStoreIsNotAskedToCreate(string json)
	{
		FakeRecordingNamedApiKeyStore store = new();

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, json).ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Creations);
	}

	[Theory]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["*","Orders*"]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["Orders*","*"]}""")]
	[InlineData("""{"name":"k","scopes":"workflows.read","workflowNames":["*","*"]}""")]
	[InlineData("""{"name":"k","scopes":"workflow.store","workflowNames":["*","Orders*"]}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_AListMixingStarWithOtherNames_Is400WithTheReason_AndTheStoreIsNotAskedToCreate(string json)
	{
		FakeRecordingNamedApiKeyStore store = new();

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, json).ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("contains *", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Empty(store.Creations);
	}

	[Theory]
	[InlineData(65, 1)]
	[InlineData(1, 257)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_TooManyOrTooLongNames_Is400_AndTheStoreIsNotAskedToCreate(int count, int length)
	{
		FakeRecordingNamedApiKeyStore store = new();
		string names = JsonSerializer.Serialize(Enumerable.Range(0, count).Select(index => new string('a', length - 1) + (char)('b' + (index % 20))));

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, $$"""{"name":"k","scopes":"workflows.read","workflowNames":{{names}}}""").ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Creations);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_ExactlyTheLimits_AreAccepted()
	{
		FakeRecordingNamedApiKeyStore store = new();
		string names = JsonSerializer.Serialize(Enumerable.Range(0, 64).Select(index => new string('a', 255) + (char)('b' + (index % 20))));

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, $$"""{"name":"k","scopes":"workflows.read","workflowNames":{{names}}}""").ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Single(store.Creations);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_RestrictedNames_OnAStoreThatKeepsNone_Is501_AndNothingIsCreated()
	{
		FakeApiKeyStore store = new();

		(HttpResponseMessage response, _) = await CreateKeyAsync(store, """{"name":"k","scopes":"workflows.read","workflowNames":["Orders"]}""").ConfigureAwait(true);
		using HttpResponseMessage disposable = response;

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
		Assert.Null(store.LastCreateRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListApiKeys_ReportsEachKeysNames()
	{
		FakeRecordingNamedApiKeyStore store = new()
		{
			Keys =
			[
				new ApiKeyMetadata { Id = Guid.NewGuid(), HubName = "default", Name = "a", KeyPrefix = "p", Scopes = "workflows.read", IsActive = true, WorkflowNames = ["Orders*"], CreatedAt = default, UpdatedAt = default },
				new ApiKeyMetadata { Id = Guid.NewGuid(), HubName = "default", Name = "b", KeyPrefix = "q", Scopes = "workflows.read", IsActive = true, CreatedAt = default, UpdatedAt = default },
			],
		};
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(new FakeWorkflowStore(), store);
		using HttpClient http = host.CreateClient();

		IReadOnlyList<ApiKeyMetadata>? keys = await http.GetFromJsonAsync<IReadOnlyList<ApiKeyMetadata>>(new Uri(KEY_ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["Orders*"], keys![0].WorkflowNames);
		Assert.Equal(["*"], keys[1].WorkflowNames);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientRecords_CarryTheNames_AndReadAnOlderServersResponseAsUnrestricted()
	{
		JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

		string request = JsonSerializer.Serialize(new CreateWorkflowApiKeyRequest { Name = "k", Scopes = "workflows.read", WorkflowNames = ["Orders*"] }, web);
		WorkflowApiKeyCreatedResponse? older = JsonSerializer.Deserialize<WorkflowApiKeyCreatedResponse>(
			"""{"id":"11111111-2222-3333-4444-555555555555","hubName":"default","name":"k","rawKey":"r","keyPrefix":"p","scopes":"workflows.read","createdAt":"2026-01-01T00:00:00+00:00"}""", web);
		WorkflowApiKeyResponse? listed = JsonSerializer.Deserialize<WorkflowApiKeyResponse>(
			"""{"id":"11111111-2222-3333-4444-555555555555","hubName":"default","name":"k","keyPrefix":"p","scopes":"workflows.read","isActive":true,"workflowNames":["A","B?"],"createdAt":"2026-01-01T00:00:00+00:00","updatedAt":"2026-01-01T00:00:00+00:00"}""", web);

		Assert.Contains("\"workflowNames\":[\"Orders*\"]", request, StringComparison.Ordinal);
		Assert.Equal(["*"], older!.WorkflowNames);
		Assert.Equal(["A", "B?"], listed!.WorkflowNames);
	}
}
