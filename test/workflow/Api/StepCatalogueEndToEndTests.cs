// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using Refit;

using DefinitionResponse = GoldBull.Workflow.Api.Client.DefinitionResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the step catalogue from end to end: a worker registers an annotated step in a store, and a caller of the API
/// over that store reads the step with its schemas and marks.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class StepCatalogueEndToEndTests
{
	private interface IShipSteps
	{
		[Step(Name = "Orders/Ship", Version = "V1", Label = "Ship", Description = "Ships an order.", ConnectionsMarked = true)]
		Task<bool> ShipAsync([ConnectionName("http")] string connection, [SecretValue] string token);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStepAWorkerRegisters_IsReadThroughTheApi_WithItsSchemaAndMarks()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ServiceCollection services = new();
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder => builder.AddAnnotatedStepsFromInterface<IShipSteps>());

		ServiceProvider workerServices = services.BuildServiceProvider();
		await using (workerServices.ConfigureAwait(true))
		{
			IWorkflowStore store = workerServices.GetRequiredService<IWorkflowStore>();
			WorkflowWorker worker = workerServices.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(cancellationToken).ConfigureAwait(true);
			await WaitForARegisteredWorkerAsync((IWorkflowWorkerRegistry)store, cancellationToken).ConfigureAwait(true);

			using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
			using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
				testServices => testServices.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store)));
			using HttpClient http = host.CreateClient();
			IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

			ApiResponse<IReadOnlyList<DefinitionResponse>> without = await api.ListDefinitionsAsync("default", cancellationToken).ConfigureAwait(true);
			ApiResponse<IReadOnlyList<DefinitionResponse>> with = await api.ListDefinitionsWithStepsAsync("default", cancellationToken).ConfigureAwait(true);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);

			Assert.Empty(without.Content!);
			DefinitionResponse step = Assert.Single(with.Content!);
			Assert.Equal(("Step", "Orders/Ship", "V1", 1), (step.Kind, step.Name, step.Version, step.WorkerCount));
			Assert.Equal(("Ship", "Ships an order."), (step.Label, step.Description));

			JsonElement properties = step.InputSchema!.Value.GetProperty("properties");
			Assert.Equal("http", properties.GetProperty("connection").GetProperty("x-connection").GetString());
			Assert.True(properties.GetProperty("token").GetProperty("writeOnly").GetBoolean());
			Assert.Equal("boolean", step.OutputSchema!.Value.GetProperty("type").GetString());
		}
	}

	// A worker registers from a task of its own once it has started.
	private static async Task WaitForARegisteredWorkerAsync(IWorkflowWorkerRegistry registry, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));

		while (await registry.ListWorkersAsync(deadline.Token).ConfigureAwait(false) is not { Count: > 0 })
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token).ConfigureAwait(false);
		}
	}
}
