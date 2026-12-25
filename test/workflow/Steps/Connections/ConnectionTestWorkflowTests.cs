// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Tests the workflow <c>Connections/TestWorkflow</c> and what the worker publishes about it and its step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class ConnectionTestWorkflowTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectionTestWorkflowTests() => _limit.CancelAfter(TimeSpan.FromSeconds(30));

	public void Dispose() => _limit.Dispose();

	[Fact]
	public async Task TheStepAndTheWorkflow_ArePublishedWithTheirConnectionMarked()
	{
		await using ConnectionStepsHost host = new();
		WorkflowWorker worker = host.Services.GetRequiredService<WorkflowWorker>();
		await worker.StartAsync(_limit.Token);
		IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)host.Services.GetRequiredService<IWorkflowStore>();
		IReadOnlyList<WorkflowWorkerInfo>? workers;
		while ((workers = await registry.ListWorkersAsync(_limit.Token)) is not { Count: > 0 })
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), _limit.Token);
		}

		await worker.StopAsync(forced: true, _limit.Token);

		WorkflowStepDescriptor step = Assert.Single(workers[0].Steps, static item => item.Name == "Connections/Test");
		WorkflowDefinitionDescriptor workflow = Assert.Single(workers[0].Definitions, static item => item.Name == "Connections/TestWorkflow");
		Assert.True(step.ConnectionsMarked);
		Assert.True(workflow.ConnectionsMarked);
		Assert.NotNull(step.Label);
		Assert.NotNull(step.Description);
		Assert.Contains("x-connection", step.InputSchema, StringComparison.Ordinal);
		Assert.Contains("x-connection", workflow.InputSchema, StringComparison.Ordinal);
	}

	// The service is asked once, whatever the outcome: nothing retries a test.
	[Theory]
	[InlineData(false, WorkflowStatus.Completed)]
	[InlineData(true, WorkflowStatus.Failed)]
	public async Task ATestThatDoesNotPass_IsNotRunAgain_AndLeavesNoSecretInTheHistory(bool testerThrows, WorkflowStatus expected)
	{
		await using ConnectionStepsHost host = new();
		host.Tester.Reason = ConnectionFailureReason.Unauthorized;
		if (testerThrows)
		{
			host.Tester.Failure = new InvalidDataException($"The service echoed {ConnectionStepsHost.SECRET}.");
		}

		WorkflowWorker worker = host.Services.GetRequiredService<WorkflowWorker>();
		WorkflowClient client = host.Services.GetRequiredService<WorkflowClient>();
		IWorkflowStore store = host.Services.GetRequiredService<IWorkflowStore>();
		await worker.StartAsync(_limit.Token);

		WorkflowInstanceId started = await client.StartWorkflowAsync(
			"Connections/TestWorkflow", "V1", new ConnectionTestWorkflowInput { ConnectionName = "crm" }, _limit.Token);
		WorkflowSnapshot? state = await client.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(20), _limit.Token);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(started.InstanceId, started.ExecutionId!, _limit.Token);
		await worker.StopAsync(forced: true, _limit.Token);

		Assert.NotNull(state);
		Assert.Equal(expected, state.Status);
		Assert.Equal(["crm"], host.Tester.Tested);
		Assert.DoesNotContain(ConnectionStepsHost.SECRET, JsonSerializer.Serialize(history), StringComparison.Ordinal);
		Assert.DoesNotContain(ConnectionStepsHost.SECRET, JsonSerializer.Serialize(state), StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheHistory_HoldsTheNameAndTheResultOnly()
	{
		await using ConnectionStepsHost host = new();
		WorkflowWorker worker = host.Services.GetRequiredService<WorkflowWorker>();
		WorkflowClient client = host.Services.GetRequiredService<WorkflowClient>();
		IWorkflowStore store = host.Services.GetRequiredService<IWorkflowStore>();
		await worker.StartAsync(_limit.Token);

		WorkflowInstanceId started = await client.StartWorkflowAsync(
			"Connections/TestWorkflow", "V1", new ConnectionTestWorkflowInput { ConnectionName = "crm" }, _limit.Token);
		WorkflowSnapshot? state = await client.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(20), _limit.Token);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(started.InstanceId, started.ExecutionId!, _limit.Token);
		await worker.StopAsync(forced: true, _limit.Token);

		Assert.NotNull(state);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains("\"succeeded\":true", state.Output, StringComparison.OrdinalIgnoreCase);
		string written = JsonSerializer.Serialize(history);
		Assert.Contains("crm", written, StringComparison.Ordinal);
		Assert.DoesNotContain(ConnectionStepsHost.SECRET, written, StringComparison.Ordinal);
	}
}
