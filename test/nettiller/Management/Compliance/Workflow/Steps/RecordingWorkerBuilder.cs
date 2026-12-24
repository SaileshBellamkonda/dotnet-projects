// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// A worker builder that keeps the names that were registered with it.
/// </summary>
internal sealed class RecordingWorkerBuilder : IWorkflowWorkerBuilder
{
	/// <summary>Gets the names and versions of the registered workflows.</summary>
	public List<(string Name, string Version)> Workflows { get; } = [];

	/// <summary>Gets what creates each registered workflow, by its name.</summary>
	public Dictionary<string, Func<IServiceProvider, WorkflowDefinition>> Definitions { get; } = [];

	/// <summary>Gets the names and versions of the registered steps.</summary>
	public List<(string Name, string Version)> Steps { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = new ServiceCollection();

	/// <summary>Runs a compliance workflow from its start until it waits or ends, without a worker or a database.</summary>
	/// <param name="workflow">The registered name of the workflow.</param>
	/// <param name="input">The input of the start request.</param>
	/// <returns>What the body asked the engine to do.</returns>
	public static IReadOnlyList<WorkflowAction> FirstTurn(string workflow, object input)
	{
		RecordingWorkerBuilder builder = new();
		_ = builder.AddNetTillerManagementComplianceSteps();
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		WorkflowReplayState state = new(
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord
			{
				EventId = -1,
				Name = workflow,
				Version = "V1",
				Instance = new WorkflowInstanceId { InstanceId = "scan", ExecutionId = "first" },
				Input = JsonPayloadSerializer.Default.Serialize(input),
			},
		]);

		return new WorkflowReplayExecutor(state, builder.Definitions[workflow](provider)).Execute();
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		Workflows.Add((name, version));
		Definitions[name] = factory;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		Steps.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner) =>
		AddStep(factory, name, version);

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
