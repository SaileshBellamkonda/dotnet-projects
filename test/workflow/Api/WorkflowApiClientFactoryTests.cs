// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves a client built over a supplied <see cref="HttpClient"/> keeps the path of its base address in front of every
/// route, which is what lets it reach the API through a forwarder mounted below a prefix.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiClientFactoryTests
{
	[Theory]
	[InlineData("https://ops.example.test/_api/workflow/", "/_api/workflow")]
	[InlineData("https://ops.example.test/_api/workflow", "/_api/workflow")]
	[InlineData("https://ops.example.test/", "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryRoute_IsCalledBelowThePathOfTheBaseAddress(string baseAddress, string prefix)
	{
		using RecordingHandler network = new();
		using HttpClient http = new(network) { BaseAddress = new Uri(baseAddress) };
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);
		IWorkflowAdminApiClient admin = WorkflowApiClientFactory.CreateAdmin(http);
		CancellationToken ct = TestContext.Current.CancellationToken;

		_ = await client.ListHubsAsync(ct).ConfigureAwait(true);
		_ = await client.GetWorkflowAsync("default", "order-1", ct).ConfigureAwait(true);
		_ = await client.ListWorkflowsAsync("default", pageSize: 5, cancellationToken: ct).ConfigureAwait(true);
		_ = await admin.RunMaintenanceAsync("default", ct).ConfigureAwait(true);

		Assert.Equal(
			[
				$"https://ops.example.test{prefix}/v1/api/hubs",
				$"https://ops.example.test{prefix}/v1/api/default/workflows/order-1",
				$"https://ops.example.test{prefix}/v1/api/default/workflows?pageSize=5",
				$"https://ops.example.test{prefix}/v1/api/default/admin/maintenance",
			],
			network.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFactory_RefusesAMissingHttpClient()
	{
		Assert.Throws<ArgumentNullException>(() => WorkflowApiClientFactory.Create(null!));
		Assert.Throws<ArgumentNullException>(() => WorkflowApiClientFactory.CreateAdmin(null!));
	}

	/// <summary>Records the address of every request and answers each with a 404.</summary>
	private sealed class RecordingHandler : HttpMessageHandler
	{
		public List<string> Requests { get; } = [];

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership transfers to the HttpClient that asked for the response.")]
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add(request.RequestUri!.AbsoluteUri);
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
		}
	}
}
