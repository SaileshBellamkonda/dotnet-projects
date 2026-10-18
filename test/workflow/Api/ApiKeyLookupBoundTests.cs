// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves a presented key too short to be an issued one costs the registered <c>IWorkflowApiKeyStore</c> nothing.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiKeyLookupBoundTests
{
	/// <summary>Verifies that a key shorter than 32 characters is refused without a lookup.</summary>
	/// <param name="length">The length of the presented key.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(31)]
	public async Task AShortKey_IsRefused_WithoutALookup(int length)
	{
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };

		HttpStatusCode status = await GetWithKeyAsync(apiKeyStore, new string('k', length)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, status);
		Assert.Empty(apiKeyStore.ValidatedKeys);
	}

	/// <summary>Verifies that a key of 32 characters or more is looked up.</summary>
	/// <param name="length">The length of the presented key.</param>
	[Theory]
	[InlineData(32)]
	[InlineData(64)]
	public async Task ALongEnoughKey_IsLookedUp(int length)
	{
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		string key = new('k', length);

		HttpStatusCode status = await GetWithKeyAsync(apiKeyStore, key).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Equal([key], apiKeyStore.ValidatedKeys);
	}

	private static async Task<HttpStatusCode> GetWithKeyAsync(FakeApiKeyStore apiKeyStore, string key)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", key);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		return response.StatusCode;
	}
}
