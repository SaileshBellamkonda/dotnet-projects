// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Reads what a worker publishes about the step contracts: the connection mark, and how the masked types appear in the
/// input schema.
/// </summary>
/// <remarks>
/// The expected schema of a masked type is what the engine derives for a type with its own JSON converter: the value
/// <c>true</c>, which accepts anything. It is recorded here because a tool that calls steps reads it.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepContractSchemaTests
{
	[Fact]
	public async Task EveryPublishedStep_ShowsItsMarks_AndItsInputSchema()
	{
		Dictionary<string, WorkflowStepDescriptor> steps = await PublishStepsAsync();

		Assert.Equal(18, steps.Count);
		Assert.All(steps.Values, step =>
		{
			Assert.True(step.ConnectionsMarked, step.Name);
			Assert.NotNull(step.InputSchema);
		});

		JsonElement connection = Properties(steps["OpsRotaPlus/SendWebhookToConnection"]);
		Assert.Equal("opsrotaplus-webhook", connection.GetProperty("connectionName").GetProperty("x-connection").GetString());

		// The step context is filled by the engine, so it is no part of the input.
		Assert.Equal(["connectionName", "payload"], connection.EnumerateObject().Select(property => property.Name));
	}

	[Fact]
	public async Task AMaskedParameter_IsPublishedAsAValueOfAnyShape()
	{
		Dictionary<string, WorkflowStepDescriptor> steps = await PublishStepsAsync();

		Assert.Equal(JsonValueKind.True, Properties(steps["OpsRotaPlus/SendSms"]).GetProperty("message").ValueKind);
		Assert.Equal(JsonValueKind.True, Properties(steps["OpsRotaPlus/GetApplicableAutomationRule"]).GetProperty("ticketData").ValueKind);
	}

	private static JsonElement Properties(WorkflowStepDescriptor step)
	{
		using JsonDocument schema = JsonDocument.Parse(step.InputSchema!);
		return schema.RootElement.GetProperty("properties").Clone();
	}

	// The engine derives a step's schema when a worker registers, so the entries are read back from the store.
	private static async Task<Dictionary<string, WorkflowStepDescriptor>> PublishStepsAsync()
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));

		ServiceCollection services = new();
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder =>
		{
			foreach (Type contract in typeof(IOpsRotaPlusCoreSteps).Assembly.GetExportedTypes().Where(type => type.IsInterface))
			{
				builder.AddAnnotatedStepsFromInterface(contract);
			}
		});

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)provider.GetRequiredService<IWorkflowStore>();
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(deadline.Token).ConfigureAwait(false);

			// A worker registers from a task of its own once it has started.
			IReadOnlyList<WorkflowWorkerInfo>? workers;
			while ((workers = await registry.ListWorkersAsync(deadline.Token).ConfigureAwait(false)) is not { Count: > 0 })
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token).ConfigureAwait(false);
			}

			await worker.StopAsync(forced: true, deadline.Token).ConfigureAwait(false);
			return workers[0].Steps.ToDictionary(step => step.Name, StringComparer.Ordinal);
		}
	}
}
