// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Documents, end to end, the API-key consequence of <see cref="HttpWorkflowStore.DeleteAsync"/>: deleting a hub
/// revokes every dynamic API key issued for it, so the key a store was provisioned with stops working — even once
/// the hub is created again — until an operator issues a new one.
/// </summary>
/// <remarks>
/// This is intended behaviour, not a defect: it is what keeps a leaked or abandoned key from outliving the hub it was
/// issued for. <see cref="HttpWorkflowStoreProvisioning"/> plays the operator's part (see
/// <see cref="ReissuingApiKeyHandler"/>), which is why the conformance kit can delete and re-create a hub on a store
/// built by it; these tests pin the underlying server behaviour that part exists for.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpWorkflowStoreKeyRevocationTests(PostgreSqlContainerFixture fixture)
{
	private const string API_KEY_HEADER = "X-API-Key";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAsync_RevokesTheKeyTheStoreWasProvisionedWith()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string hubName = $"revocation-{Guid.NewGuid():N}";
		ProvisionedHttpWorkflowStore provisioned = await HttpWorkflowStoreProvisioning.CreateProvisionedStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(true);
		await using (provisioned.Store.ConfigureAwait(false))
		{
			string? originalKey = provisioned.Keys.CurrentKey;
			Assert.NotNull(originalKey);
			Assert.NotEqual(HttpStatusCode.Unauthorized, await ProbeStoreRouteAsync(provisioned, hubName, originalKey, cancellationToken).ConfigureAwait(true));

			await provisioned.Store.DeleteAsync(cancellationToken).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Unauthorized, await ProbeStoreRouteAsync(provisioned, hubName, originalKey, cancellationToken).ConfigureAwait(true));
			Assert.Null(provisioned.Keys.CurrentKey);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RecreatedHub_RejectsTheOldKeyAndAcceptsANewlyIssuedOne()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string hubName = $"revocation-{Guid.NewGuid():N}";
		ProvisionedHttpWorkflowStore provisioned = await HttpWorkflowStoreProvisioning.CreateProvisionedStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(true);
		await using (provisioned.Store.ConfigureAwait(false))
		{
			string? oldKey = provisioned.Keys.CurrentKey;
			Assert.NotNull(oldKey);

			await provisioned.Store.DeleteAsync(cancellationToken).ConfigureAwait(true);
			await provisioned.Store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(true);

			// The hub exists again, but the key issued for its previous incarnation is still revoked.
			Assert.Equal(HttpStatusCode.Unauthorized, await ProbeStoreRouteAsync(provisioned, hubName, oldKey, cancellationToken).ConfigureAwait(true));

			// The operator's remedy: a newly issued key authorizes the store plane again, on a raw request and through the store.
			string? newKey = provisioned.Keys.CurrentKey;
			Assert.NotNull(newKey);
			Assert.NotEqual(oldKey, newKey);
			Assert.NotEqual(HttpStatusCode.Unauthorized, await ProbeStoreRouteAsync(provisioned, hubName, newKey, cancellationToken).ConfigureAwait(true));

			string instanceId = $"{nameof(RecreatedHub_RejectsTheOldKeyAndAcceptsANewlyIssuedOne)}-{Guid.NewGuid():N}";
			await provisioned.Store.CreateWorkflowAsync(new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "KeyRevocationTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			}, cancellationToken).ConfigureAwait(true);

			Assert.NotNull(await provisioned.Store.GetWorkflowStateAsync(instanceId, null, cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateIfNotExistsAsync_WhenTheHubStillExists_KeepsTheCurrentKey()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string hubName = $"revocation-{Guid.NewGuid():N}";
		ProvisionedHttpWorkflowStore provisioned = await HttpWorkflowStoreProvisioning.CreateProvisionedStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(true);
		await using (provisioned.Store.ConfigureAwait(false))
		{
			string? key = provisioned.Keys.CurrentKey;
			Assert.NotNull(key);

			await provisioned.Store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(true);

			// Creation is idempotent and revokes nothing, so the key issued at provisioning time is still the one in use.
			Assert.Equal(key, provisioned.Keys.CurrentKey);
			Assert.NotEqual(HttpStatusCode.Unauthorized, await ProbeStoreRouteAsync(provisioned, hubName, key, cancellationToken).ConfigureAwait(true));
		}
	}

	/// <summary>Sends a raw store-plane read for an instance that does not exist, authenticating with exactly the given key.</summary>
	/// <param name="provisioned">The provisioned store whose host to talk to.</param>
	/// <param name="hubName">The task hub to address.</param>
	/// <param name="apiKey">The API key to present as <c>X-API-Key</c>.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The response status: <c>401</c> when the key is not accepted, anything else (here <c>404</c>) once it is.</returns>
	private static async Task<HttpStatusCode> ProbeStoreRouteAsync(ProvisionedHttpWorkflowStore provisioned, string hubName, string apiKey, CancellationToken cancellationToken)
	{
		using HttpClient probeClient = provisioned.CreateProbeClient();
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"/v1/api/{hubName}/store/state/no-such-instance", UriKind.Relative));
		request.Headers.Add(API_KEY_HEADER, apiKey);

		using HttpResponseMessage response = await probeClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}
}
