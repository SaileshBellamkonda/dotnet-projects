// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>The connector client against the real routes.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorApiClientTests
{
	[Fact]
	public async Task EveryOperation_RoundTrips()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders");
		(HttpClient http, IWorkflowConnectorApiClient api) = host.CreateApiClient();
		using HttpClient owned = http;
		string document = ConnectorTestHost.Document() + "\n";

		using ApiResponse<WorkflowConnectorValidationResponse> valid = await api.ValidateConnectorAsync("default", document, cancellationToken);
		Assert.Empty(valid.Content!.Problems);
		Assert.Equal(2, valid.Content.StepCount);

		// The text goes as it is, not as a JSON string: what is stored is what was passed.
		using ApiResponse<WorkflowConnectorResponse> published = await api.PublishConnectorAsync("default", "crm", document, cancellationToken);
		Assert.Equal(HttpStatusCode.Created, published.StatusCode);
		Assert.Equal(WorkflowConnectorVersion.ComputeSha256(document), published.Content!.Sha256);

		using ApiResponse<IReadOnlyList<WorkflowConnectorResponse>> list = await api.ListConnectorsAsync("default", cancellationToken);
		Assert.Equal("Active", Assert.Single(list.Content!).Status);

		using ApiResponse<WorkflowConnectorDetailResponse> view = await api.GetConnectorAsync("default", "crm", 1, cancellationToken);
		Assert.Equal(document, view.Content!.Document);
		Assert.Equal("orders/RestPublished/crm/get", view.Content.StepNames[0]);
		Assert.True(view.Content.StepNamesKeyed);

		TestWorkflowConnectorRequest request = new() { Connection = "crm", Arguments = JsonElement.Parse("""{"id":"1"}""") };
		using ApiResponse<StartWorkflowResponse> run = await api.TestConnectorAsync("default", "crm", 1, "get", request, cancellationToken);
		Assert.Equal(HttpStatusCode.Created, run.StatusCode);
		Assert.NotEmpty(run.Content!.InstanceId);

		using ApiResponse<WorkflowConnectorResponse> retired = await api.RetireConnectorAsync("default", "crm", 1, cancellationToken);
		Assert.Equal("Retired", retired.Content!.Status);
		using ApiResponse<WorkflowConnectorResponse> blocked = await api.BlockConnectorAsync("default", "crm", 1, cancellationToken);
		Assert.Equal("Blocked", blocked.Content!.Status);

		MemoryStream description = new(Encoding.UTF8.GetBytes(
			"""{"openapi":"3.0.3","info":{"title":"Invented","version":"1"},"paths":{"/a":{"get":{"operationId":"a","responses":{"200":{"description":"ok"}}}},"/b":{"get":{"operationId":"b","responses":{"200":{"description":"ok"}}}},"/c":{"get":{"operationId":"c","responses":{"200":{"description":"ok"}}}}}}"""));
		await using ConfiguredAsyncDisposable descriptionRelease = description.ConfigureAwait(true);
		using ApiResponse<WorkflowConnectorImportResponse> imported = await api.ImportConnectorAsync("default", "things", description, 2, ["a", "b"], cancellationToken);
		Assert.Empty(imported.Content!.Errors);
		Assert.Contains("\"b\":", imported.Content.Document, StringComparison.Ordinal);
		Assert.DoesNotContain("\"c\":", imported.Content.Document, StringComparison.Ordinal);
	}

	[Fact]
	public void AddWorkflowConnectorApiClient_RegistersTheClient()
	{
		ServiceCollection services = [];
		services.AddWorkflowConnectorApiClient(new Uri("https://workflow.test"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<IWorkflowConnectorApiClient>());
	}
}
