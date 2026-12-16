// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Cryptography;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

using Refit;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowAdminEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_ReachesTheStore_AndReturnsTheRawKeyExactlyOnce()
	{
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new()
		{
			CreatedResult = new ApiKeyCreated
			{
				Id = Guid.NewGuid(),
				HubName = "default",
				Name = "worker-1",
				RawKey = "wfk_the-raw-key-value",
				KeyPrefix = "wfk_the-raw",
				Scopes = "workflow.store",
				CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			},
		};
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/admin/keys", UriKind.Relative),
			new CreateApiKeyRequest { Name = "worker-1", Scopes = "workflow.store" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		ApiKeyCreated? body = await response.Content.ReadFromJsonAsync<ApiKeyCreated>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("wfk_the-raw-key-value", body!.RawKey);
		Assert.Equal(("default", "worker-1", "workflow.store"), apiKeyStore.LastCreateRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RevokeApiKey_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new();
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();
		Guid keyId = Guid.NewGuid();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri($"/v1/api/default/admin/keys/{keyId}", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(keyId, apiKeyStore.LastRevokedKeyId);
		Assert.Equal("default", apiKeyStore.LastRevokedHub);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RevokeApiKey_UnknownKeyId_Is404()
	{
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new() { RevokeException = new ApiKeyNotFoundException("no such key") };
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri($"/v1/api/default/admin/keys/{Guid.NewGuid()}", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListApiKeys_ReturnsTheKeys_NeverIncludingAHashOrRawValue()
	{
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new()
		{
			Keys =
			[
				new ApiKeyMetadata
				{
					Id = Guid.NewGuid(),
					HubName = "default",
					Name = "worker-1",
					KeyPrefix = "wfk_the-raw",
					Scopes = "workflow.store",
					IsActive = true,
					CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
					UpdatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
				},
			],
		};
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/admin/keys", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain("hash", json, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("rawKey", json, StringComparison.OrdinalIgnoreCase);

		IReadOnlyList<ApiKeyMetadata>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<ApiKeyMetadata>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("worker-1", Assert.Single(body!).Name);
		Assert.Equal("default", apiKeyStore.LastListedHub);
	}

	[Theory]
	[InlineData("keys", false)]
	[InlineData("keys/00000000-0000-0000-0000-000000000001", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApiKeyRoutes_NoDynamicStoreRegistered_Is501(string routeSuffix, bool isDelete)
	{
		// No WithApiKeyStore call at all - proves a deployment that never opted into dynamic keys gets a clear
		// capability signal rather than a 404 that could be confused with an unknown task hub.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		Uri uri = new($"/v1/api/default/admin/{routeSuffix}", UriKind.Relative);

		using HttpResponseMessage response = isDelete
			? await http.DeleteAsync(uri, TestContext.Current.CancellationToken).ConfigureAwait(true)
			: await http.GetAsync(uri, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateApiKey_UnknownTaskHub_Is404()
	{
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using HttpClient http = factory.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/unknown-hub/admin/keys", UriKind.Relative),
			new CreateApiKeyRequest { Name = "worker-1", Scopes = "workflow.store" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}
}
