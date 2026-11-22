// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// An <see cref="IWorkflowWorkerBuilder"/> that records every call made on it, including the owner that a step is registered with, instead of building a worker.
/// </summary>
/// <remarks>
/// It overrides the overload of <c>AddStep</c> that takes an owner, which the interface only declares by default, so a test can tell a registration made with an owner from one made without.
/// </remarks>
/// <param name="services">The service collection the builder reports as its own.</param>
internal sealed class OwnerRecordingWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the name, version and owner of every step registered with an owner, in order.</summary>
	public List<(string Name, string Version, string Owner)> OwnedSteps { get; } = [];

	/// <summary>Gets the name and version of every step registered without an owner, in order.</summary>
	public List<(string Name, string Version)> UnownedSteps { get; } = [];

	/// <summary>Gets or sets an exception that the next step registered without an owner throws instead of being recorded; it is cleared when thrown.</summary>
	public Exception? FailNextUnownedStep { get; set; }

	/// <summary>Gets or sets how many steps registered with an owner the builder accepts before the next one throws, once; the property is cleared when it throws, and <see langword="null"/> means that none fails.</summary>
	public int? FailAfterOwnedSteps { get; set; }

	/// <summary>Gets the name and version of every workflow registered.</summary>
	public List<(string Name, string Version)> Workflows { get; } = [];

	/// <summary>Gets the name of every entity registered.</summary>
	public List<string> Entities { get; } = [];

	/// <summary>Gets how many middleware of the workflow dispatch pipeline were added.</summary>
	public int WorkflowMiddleware { get; private set; }

	/// <summary>Gets how many middleware of the step dispatch pipeline were added.</summary>
	public int StepMiddleware { get; private set; }

	/// <summary>Gets how many middleware of the entity dispatch pipeline were added.</summary>
	public int EntityMiddleware { get; private set; }

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		Workflows.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		if (FailNextUnownedStep is { } failure)
		{
			FailNextUnownedStep = null;
			throw failure;
		}

		UnownedSteps.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner)
	{
		if (FailAfterOwnedSteps is { } accepted && OwnedSteps.Count >= accepted)
		{
			FailAfterOwnedSteps = null;
			throw new InvalidOperationException("The engine refuses the registration.");
		}

		OwnedSteps.Add((name, version, owner));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name)
	{
		Entities.Add(name);
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		WorkflowMiddleware++;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		StepMiddleware++;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		EntityMiddleware++;
		return this;
	}
}
