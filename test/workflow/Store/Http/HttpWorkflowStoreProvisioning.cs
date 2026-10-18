// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Serialization.Metadata;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Builds a fresh, fully provisioned <see cref="HttpWorkflowStore"/> — shared by both
/// <see cref="HttpWorkflowStoreFactory"/> and <see cref="HttpWorkflowStateStoreFactory"/>, since neither the
/// <c>IWorkflowStoreFactory</c> nor the <c>IWorkflowStateStoreFactory</c> conformance kit needs a different
/// provisioning story — <see cref="HttpWorkflowStore"/> is the one class implementing the full aggregate, with no
/// separate state-only type the way <c>PostgreSqlWorkflowStateStore</c> is for the PostgreSQL provider.
/// </summary>
/// <remarks>
/// <para>
/// <strong>One host per hub, sharing one connection pool.</strong> <see cref="PostgreSqlContainerFixture.DataSource"/>
/// is registered as a keyed override for the requested hub name — replacing, after <c>Program.cs</c>'s own
/// <c>AddNpgsqlDataSource</c> call already ran, the pool <c>AddPostgreSqlWorkflowStore</c>'s lazily-resolving
/// factory delegate reads from at first use. <c>AddPostgreSqlApiKeyStore</c> is registered the same way, against the
/// same keyed data source, so <c>/admin/keys</c> answers with a genuine key rather than the <c>501</c> a deployment
/// that never opts into dynamic keys gets. Building a fresh, lightweight, socket-less <see cref="WebApplicationFactory{TEntryPoint}"/>
/// per call (mirroring <c>RealStoreWorkerRoundTripTests</c>) is therefore cheap: nothing scarce is opened per host,
/// only the shared pool every host reads from.
/// </para>
/// <para>
/// <strong>Provisioning genuinely goes through the admin plane.</strong> A locally signed JWT carrying the
/// <c>workflow.admin</c> scope creates the hub and mints a <c>workflow.store</c>-scoped API key, exactly as a real
/// deployment's operator would — proving the admin-issuance path this conformance run exists to exercise, not just
/// <see cref="HttpWorkflowStore"/>'s claim/checkpoint plumbing.
/// </para>
/// <para>
/// <strong>Keys are re-issued after a hub delete, because the server revokes them.</strong> Deleting a hub
/// deliberately revokes every dynamic API key issued for it, including the one minted here, so a store that deletes
/// and re-creates its hub (the conformance kit's <c>DeleteAsync_RemovesEveryInstanceTheTaskHubHeld</c>) would get
/// <c>401</c> on its next store call if it kept sending the original key. The store's <see cref="HttpClient"/>
/// therefore carries a <see cref="ReissuingApiKeyHandler"/> instead of a fixed <c>X-API-Key</c> default header: it
/// forgets the key after a successful hub delete and, after the hub is created again, issues a new one through the
/// same admin-JWT call as the first — what an operator has to do by hand against a real deployment. The admin JWT
/// stays a default <c>Authorization</c> header, so the lifecycle members keep working throughout.
/// </para>
/// </remarks>
internal static class HttpWorkflowStoreProvisioning
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-store-http-tests";

	/// <summary>Matches <c>PostgreSqlWorkflowStoreFactory</c>'s own value — both providers ultimately checkpoint through the same stored procedures.</summary>
	public static TimeSpan LeaseDuration { get; } = TimeSpan.FromSeconds(2);

	/// <summary>Provisions a hub via the admin plane and returns a store bound to it via a freshly minted API key.</summary>
	/// <param name="fixture">The shared container fixture supplying the connection pool every host reads from.</param>
	/// <param name="hubName">The task hub name to provision and bind the returned store to.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>A store ready for <see cref="IWorkflowStoreLifecycle.CreateIfNotExistsAsync"/>.</returns>
	public static async Task<HttpWorkflowStore> CreateStoreAsync(PostgreSqlContainerFixture fixture, string hubName, CancellationToken cancellationToken = default)
		=> (await CreateProvisionedStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(false)).Store;

	/// <summary>
	/// Provisions a hub exactly like <see cref="CreateStoreAsync"/>, and also returns the key handler and a raw-request
	/// client for tests that need to look beneath the store.
	/// </summary>
	/// <param name="fixture">The shared container fixture supplying the connection pool every host reads from.</param>
	/// <param name="hubName">The task hub name to provision and bind the returned store to.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The provisioned store, ready for <see cref="IWorkflowStoreLifecycle.CreateIfNotExistsAsync"/>, with its key handler and host.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The API factory (and the host built from it), the admin client and the key handler are owned by the returned store's HttpClient and disposed with it; a failure before the store exists disposes them in the catch below.")]
	public static async Task<ProvisionedHttpWorkflowStore> CreateProvisionedStoreAsync(PostgreSqlContainerFixture fixture, string hubName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(fixture);
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);

		// Before any host is built: one with the key store does not start where the platform has no HMAC-SHA3-256.
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);

		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string adminToken = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, ["workflow.admin"]);

		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:Authority"] = "https://localhost/unreachable-issuer",
			["WorkflowApi:Authentication:Audience"] = AUDIENCE,
			["WorkflowApi:Authentication:RequireHttpsMetadata"] = "false",
			["WorkflowApi:EnableStore"] = "true",
			["WorkflowApi:EnableAdmin"] = "true",
			// Never actually connected to - AddNpgsqlDataSource builds its pool lazily, and the keyed override below
			// replaces it before anything resolves it. Only present to satisfy Program.cs's own startup guard.
			[$"WorkflowApi:TaskHubs:{hubName}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
			[$"WorkflowApi:TaskHubs:{hubName}:LeaseDuration"] = LeaseDuration.ToString(),
		};

		// Sets process-wide environment variables, which it restores when it is disposed: the store's HttpClient does that, through
		// the key handler, and a failure on the way here does it below.
		WorkflowApiFactory apiFactory = new(settings);
		HttpClient? adminClient = null;
		HttpClient? httpClient = null;

		try
		{
			WebApplicationFactory<Program> host = apiFactory.WithLocalJwtSigningKey(
				signingKey,
				ISSUER,
				AUDIENCE,
				services =>
				{
					services.AddKeyedSingleton<NpgsqlDataSource>(hubName, fixture.DataSource);
					services.AddPostgreSqlApiKeyStore(
						static options => options.Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER,
						npgsqlDataSourceServiceKey: hubName);
				});

			// Issues API keys for the whole life of the store (including the replacement after a hub delete), so it carries
			// only the admin JWT and is handed to the key handler below, which disposes it with the store's HttpClient.
			adminClient = host.CreateClient();
			adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

			using (HttpResponseMessage createResponse = await adminClient.PostAsync(
				new Uri($"/v1/api/{Uri.EscapeDataString(hubName)}/admin/create", UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false))
			{
				createResponse.EnsureSuccessStatusCode();
			}

			string initialKey = await IssueStoreApiKeyAsync(adminClient, hubName, cancellationToken).ConfigureAwait(false);
			ReissuingApiKeyHandler keyHandler = new(hubName, initialKey, adminClient, apiFactory);

			// The store's own client: the handler attaches the hub's current key to store routes, the admin JWT is the
			// default Authorization header the lifecycle members (/admin/*) authenticate with.
			httpClient = host.CreateDefaultClient(host.ClientOptions.BaseAddress, keyHandler);
			httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

			RefitSettings refitSettings = new()
			{
				ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
				{
					TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
					PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
					DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
					PropertyNameCaseInsensitive = true,
					Converters = { new JsonStringEnumConverter() },
				}),
			};

			IWorkflowStoreApiClient apiClient = RestService.ForGenerated<IWorkflowStoreApiClient>(httpClient, refitSettings);
			return new ProvisionedHttpWorkflowStore(new HttpWorkflowStore(apiClient, httpClient, hubName, httpClient.Timeout), keyHandler, host);
		}
		catch
		{
			httpClient?.Dispose();
			adminClient?.Dispose();
			await apiFactory.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>
	/// Mints a <c>workflow.store</c>-scoped dynamic API key for a hub through the admin plane
	/// (<c>POST /v1/api/{taskHub}/admin/keys</c>) — the call an operator makes, both when provisioning a hub and again
	/// after re-creating one whose keys a delete revoked.
	/// </summary>
	/// <param name="adminClient">A client carrying the admin JWT, with a base address pointing at the in-process host.</param>
	/// <param name="hubName">The task hub to issue the key for.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The raw key, returned by the server exactly once.</returns>
	public static async Task<string> IssueStoreApiKeyAsync(HttpClient adminClient, string hubName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(adminClient);
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);

		using HttpResponseMessage keyResponse = await adminClient.PostAsJsonAsync(
			new Uri($"/v1/api/{Uri.EscapeDataString(hubName)}/admin/keys", UriKind.Relative),
			new { Name = "conformance", Scopes = "workflow.store" },
			cancellationToken).ConfigureAwait(false);

		keyResponse.EnsureSuccessStatusCode();
		ApiKeyCreated created = (await keyResponse.Content.ReadFromJsonAsync<ApiKeyCreated>(cancellationToken).ConfigureAwait(false))!;
		return created.RawKey;
	}
}
