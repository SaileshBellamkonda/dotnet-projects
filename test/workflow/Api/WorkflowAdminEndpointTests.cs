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

/// <summary>
/// Proves the admin-plane endpoints (<c>WorkflowAdminEndpoints</c>) reach the resolved store's
/// <c>CreateIfNotExistsAsync</c>/<c>DeleteAsync</c> members, reach an optionally registered
/// <see cref="IWorkflowApiKeyStore"/> for key issuance/revocation/listing, and resolve an unknown task hub to
/// <c>404</c>, the same way <c>WorkflowStoreEndpointTests</c> proves the store plane.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowAdminEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateHub_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsync(
			new Uri("/v1/api/default/admin/create", UriKind.Relative),
			content: null,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(store.CreateIfNotExistsCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri("/v1/api/default/admin", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(store.DeleteCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_RevokesEveryKeyListedForTheRouteSegment()
	{
		// A dynamic key is looked up by the route's taskHub, but a provider's own IWorkflowStore.HubName is a
		// separately configurable value that need not match it -- DeleteHub must revoke by the route segment
		// explicitly rather than trust the store's own cleanup to have covered the same keys.
		Guid keyA = Guid.NewGuid();
		Guid keyB = Guid.NewGuid();
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new()
		{
			Keys =
			[
				new ApiKeyMetadata { Id = keyA, HubName = "default", Name = "a", KeyPrefix = "wfk_a", Scopes = "workflow.store", IsActive = true, CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
				new ApiKeyMetadata { Id = keyB, HubName = "default", Name = "b", KeyPrefix = "wfk_b", Scopes = "workflow.store", IsActive = true, CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
			],
		};
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri("/v1/api/default/admin", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(store.DeleteCalled);
		Assert.Equal("default", apiKeyStore.LastListedHub);
		Assert.Equal([keyA, keyB], apiKeyStore.RevokedKeyIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WithoutAnApiKeyStore_StillIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri("/v1/api/default/admin", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(store.DeleteCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_ARevokeThatIsAlreadyGone_StillRevokesTheRest_AndIsNoContent()
	{
		Guid alreadyGone = Guid.NewGuid();
		Guid stillActive = Guid.NewGuid();
		FakeWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new()
		{
			Keys =
			[
				new ApiKeyMetadata { Id = alreadyGone, HubName = "default", Name = "a", KeyPrefix = "wfk_a", Scopes = "workflow.store", IsActive = true, CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
				new ApiKeyMetadata { Id = stillActive, HubName = "default", Name = "b", KeyPrefix = "wfk_b", Scopes = "workflow.store", IsActive = true, CreatedAt = DateTime.UnixEpoch, UpdatedAt = DateTime.UnixEpoch },
			],
		};
		apiKeyStore.RevokeExceptionsByKeyId[alreadyGone] = new ApiKeyNotFoundException("no such key");
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.DeleteAsync(
			new Uri("/v1/api/default/admin", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal([alreadyGone, stillActive], apiKeyStore.RevokedKeyIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAdminClient_ReachesEveryAdminRoute_AndReadsWhatTheyAnswer()
	{
		Guid keyId = Guid.NewGuid();
		DateTime created = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
		FakeMaintainableWorkflowStore store = new();
		FakeApiKeyStore apiKeyStore = new()
		{
			CreatedResult = new ApiKeyCreated { Id = keyId, HubName = "default", Name = "worker-1", RawKey = "wfk_raw", KeyPrefix = "wfk_r", Scopes = "workflow.store", CreatedAt = created },
			Keys = [new ApiKeyMetadata { Id = keyId, HubName = "default", Name = "worker-1", KeyPrefix = "wfk_r", Scopes = "workflow.store", IsActive = true, CreatedAt = created, UpdatedAt = created }],
		};
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndApiKeyStore(store, apiKeyStore);
		using HttpClient http = host.CreateClient();
		IWorkflowAdminApiClient client = WorkflowApiClientFactory.CreateAdmin(http);
		CancellationToken ct = TestContext.Current.CancellationToken;

		ApiResponse<string> hubCreated = await client.CreateHubAsync("default", ct).ConfigureAwait(true);
		ApiResponse<WorkflowApiKeyCreatedResponse> key = await client.CreateApiKeyAsync("default", new CreateWorkflowApiKeyRequest { Name = "worker-1", Scopes = "workflow.store" }, ct).ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowApiKeyResponse>> keys = await client.ListApiKeysAsync("default", ct).ConfigureAwait(true);
		ApiResponse<string> revoked = await client.RevokeApiKeyAsync("default", keyId, ct).ConfigureAwait(true);
		ApiResponse<string> maintained = await client.RunMaintenanceAsync("default", ct).ConfigureAwait(true);
		ApiResponse<string> hubDeleted = await client.DeleteHubAsync("default", ct).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, hubCreated.StatusCode);
		Assert.True(store.CreateIfNotExistsCalled);
		Assert.True(key.IsSuccessStatusCode, (key.Error as ApiException)?.Content);
		Assert.Equal("wfk_raw", key.Content!.RawKey);
		Assert.Equal(new DateTimeOffset(created), key.Content.CreatedAt);
		Assert.Equal(("default", "worker-1", "workflow.store"), apiKeyStore.LastCreateRequest);
		Assert.True(keys.IsSuccessStatusCode, (keys.Error as ApiException)?.Content);
		Assert.True(Assert.Single(keys.Content!).IsActive);
		Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, maintained.StatusCode);
		Assert.Equal(1, store.MaintenanceCalls);
		Assert.Equal(HttpStatusCode.NoContent, hubDeleted.StatusCode);
		Assert.True(store.DeleteCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenance_RunsOneRound_AndIsNoContent()
	{
		FakeMaintainableWorkflowStore store = new();

		using HttpResponseMessage response = await PostMaintenanceAsync(store).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(1, store.MaintenanceCalls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenance_WhileARoundIsAlreadyRunning_IsAConflict()
	{
		FakeMaintainableWorkflowStore store = new() { MaintenanceRuns = false };

		using HttpResponseMessage response = await PostMaintenanceAsync(store).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenance_ThePartitionStepRefused_IsAProblemNamingTheRoleAndNothingOfTheDatabase()
	{
		FakeMaintainableWorkflowStore store = new()
		{
			MaintenanceFailure = new PartitionMaintenanceRefusedException("must be owner of table executions_2020_01 (Host=db.internal;Username=app)", "42501"),
		};

		using HttpResponseMessage response = await PostMaintenanceAsync(store).ConfigureAwait(true);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Contains("partition step was refused", body, StringComparison.Ordinal);
		Assert.Contains("member of goldbull_owner", body, StringComparison.Ordinal);
		Assert.DoesNotContain("executions_2020_01", body, StringComparison.Ordinal);
		Assert.DoesNotContain("db.internal", body, StringComparison.Ordinal);
		Assert.DoesNotContain("42501", body, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenance_OnAStoreWithoutTheFacet_Is501()
	{
		using HttpResponseMessage response = await PostMaintenanceAsync(new FakeWorkflowStore()).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsTheAdminFeaturesThisDeploymentCanServe(bool adminMapped, bool full)
	{
		// With the plane unmapped nothing is offered, whatever the store and the key store could do.
		FakeWorkflowStore store = full || !adminMapped ? new FakeMaintainableWorkflowStore() : new FakeWorkflowStore();
		using WorkflowApiFactory factory = new(adminMapped ? AdminEnabledSettings() : WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = full || !adminMapped
			? factory.WithStoreAndApiKeyStore(store, new FakeApiKeyStore())
			: factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		JsonElement features = document.RootElement.GetProperty("features");
		Assert.Equal(adminMapped, features.GetProperty(WorkflowApiFeatures.ADMIN).GetBoolean());
		Assert.Equal(full, features.GetProperty(WorkflowApiFeatures.ADMIN_API_KEYS).GetBoolean());
		Assert.Equal(full, features.GetProperty(WorkflowApiFeatures.ADMIN_MAINTENANCE).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_WithTheSampleHostsApiKeyStoreConfigured_ReportsTheKeyRoutes()
	{
		// The sample host registers the PostgreSQL key store only when given its database. Nothing connects to it here.
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);
		Dictionary<string, string?> settings = AdminEnabledSettings();
		settings["ApiKeyStore:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		settings["ApiKeyStore:Pepper"] = ApiKeyStoreTestPlatform.TEST_PEPPER;
		using WorkflowApiFactory factory = new(settings);
		using HttpClient http = factory.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.ADMIN_API_KEYS).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Entrypoint_TheSampleHost_BindsThePeppersOfTheApiKeyStore()
	{
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);
		Dictionary<string, string?> settings = AdminEnabledSettings();
		settings["ApiKeyStore:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		settings["ApiKeyStore:Pepper"] = ApiKeyStoreTestPlatform.TEST_PEPPER;
		settings["ApiKeyStore:PepperVersion"] = "3";
		settings["ApiKeyStore:AcceptedPeppers:0:Version"] = "2";
		settings["ApiKeyStore:AcceptedPeppers:0:Value"] = ApiKeyStoreTestPlatform.TEST_PEPPER;
		using WorkflowApiFactory factory = new(settings);

		PostgreSqlApiKeyStoreOptions options = factory.Services.GetRequiredService<IOptions<PostgreSqlApiKeyStoreOptions>>().Value;

		Assert.Equal((short)3, options.PepperVersion);
		PostgreSqlApiKeyStorePepper accepted = Assert.Single(options.AcceptedPeppers);
		Assert.Equal((short)2, accepted.Version);
		Assert.Equal(ApiKeyStoreTestPlatform.TEST_PEPPER, accepted.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Entrypoint_TheSampleHostsApiKeyStoreWithoutAPepper_DoesNotStart()
	{
		Dictionary<string, string?> settings = AdminEnabledSettings();
		settings["ApiKeyStore:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		using WorkflowApiFactory factory = new(settings);

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

		Assert.Contains(exception.Failures, static failure => failure.StartsWith("PostgreSqlApiKeyStoreOptions.Pepper ", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("/v1/api/unknown-hub/admin/create", true)]
	[InlineData("/v1/api/unknown-hub/admin", false)]
	[InlineData("/v1/api/unknown-hub/admin/maintenance", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AdminRoute_UnknownTaskHub_Is404(string route, bool isCreate)
	{
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using HttpClient http = factory.CreateClient();
		Uri uri = new(route, UriKind.Relative);

		using HttpResponseMessage response = isCreate
			? await http.PostAsync(uri, content: null, TestContext.Current.CancellationToken).ConfigureAwait(true)
			: await http.DeleteAsync(uri, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AdminPlane_RejectsAValidApiKey_EvenCarryingTheAdminScope()
	{
		// The inverse of WorkflowStoreEndpointTests.StorePlane_RejectsAValidJwtBearerToken_EvenCarryingTheStoreScope:
		// a correctly scoped API key -- including one this same plane could issue -- must still be rejected here.
		// Without this pin, key issuance would be a key-mints-more-keys escalation path back into itself.
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "admin-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.ADMIN;
		using WorkflowApiFactory factory = new(settings);
		FakeWorkflowStore store = new();
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", "admin-key");

		using HttpResponseMessage response = await http.PostAsync(
			new Uri("/v1/api/default/admin/create", UriKind.Relative),
			content: null,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
		Assert.False(store.CreateIfNotExistsCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AdminPlane_AcceptsAValidJwtBearerTokenCarryingTheAdminScope()
	{
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.ADMIN]);

		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableAdmin"] = "true";
		using WorkflowApiFactory factory = new(settings);
		FakeWorkflowStore store = new();
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(store, signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.PostAsync(
			new Uri("/v1/api/default/admin/create", UriKind.Relative),
			content: null,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(store.CreateIfNotExistsCalled);
	}

	private static async Task<HttpResponseMessage> PostMaintenanceAsync(FakeWorkflowStore store)
	{
		using WorkflowApiFactory factory = new(AdminEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		return await http.PostAsync(
			new Uri("/v1/api/default/admin/maintenance", UriKind.Relative),
			content: null,
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static Dictionary<string, string?> AdminEnabledSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableAdmin"] = "true";
		return settings;
	}
}
