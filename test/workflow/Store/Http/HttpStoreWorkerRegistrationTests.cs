// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Api;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Store;

/// <summary>Proves what the store plane takes from a worker that registers over HTTP.</summary>
[Collection(nameof(HttpStoreInProcessHostCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpStoreWorkerRegistrationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RegisterWorker_WithoutAStepsProperty_IsKeptWithNoSteps()
	{
		FakeWorkerRegistryWorkflowStore store = new();
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";

		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		// The body of a worker built before steps were registered, written out because today's record always has the property.
		using StringContent body = new(
			"""{"workerId":"worker-1","heartbeatInterval":"00:00:30","definitions":[]}""", Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await http.PostAsync(
			new Uri("/v1/api/default/store/workers/register", UriKind.Relative), body, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal("worker-1", store.LastRegistration!.WorkerId);
		Assert.Empty(store.LastRegistration.Steps);
	}
}
