// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class ContributedStepsTests
{
	/// <summary>
	/// Verifies that the wrapper reports the service collection of the builder it wraps.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_ReportsTheServicesOfTheWrappedBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder inner = new(services);
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IServiceCollection reported = wrapper.Services;

		// Assert
		Assert.Same(services, reported);
	}

	/// <summary>
	/// Verifies that a step registered through the wrapper reaches the wrapped builder with the owner, and not without one, and that the wrapper is returned for chaining.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddStep_PassesTheOwnerToTheWrappedBuilder()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddStep(_unused, "Lab/Echo", "V1");

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal([("Lab/Echo", "V1", "Lab.Steps")], inner.OwnedSteps);
		Assert.Empty(inner.UnownedSteps);
	}

	/// <summary>
	/// Verifies that a workflow registered through the wrapper reaches the wrapped builder, and that the wrapper is returned for chaining.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddWorkflow_ForwardsToTheWrappedBuilder()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddWorkflow(static _ => throw new NotSupportedException(), "Lab/Flow", "V2");

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal([("Lab/Flow", "V2")], inner.Workflows);
	}

	/// <summary>
	/// Verifies that an entity registered through the wrapper reaches the wrapped builder, and that the wrapper is returned for chaining.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddEntity_ForwardsToTheWrappedBuilder()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddEntity(static _ => throw new NotSupportedException(), "lab-entity");

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal(["lab-entity"], inner.Entities);
	}

	/// <summary>
	/// Verifies that a middleware of the workflow dispatch pipeline added through the wrapper reaches that pipeline of the wrapped builder, and no other.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddWorkflowDispatcherMiddleware_ForwardsToTheWorkflowPipeline()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddWorkflowDispatcherMiddleware(static (_, next) => next());

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal((1, 0, 0), (inner.WorkflowMiddleware, inner.StepMiddleware, inner.EntityMiddleware));
	}

	/// <summary>
	/// Verifies that a middleware of the step dispatch pipeline added through the wrapper reaches that pipeline of the wrapped builder, and no other.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddStepDispatcherMiddleware_ForwardsToTheStepPipeline()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddStepDispatcherMiddleware(static (_, next) => next());

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal((0, 1, 0), (inner.WorkflowMiddleware, inner.StepMiddleware, inner.EntityMiddleware));
	}

	/// <summary>
	/// Verifies that a middleware of the entity dispatch pipeline added through the wrapper reaches that pipeline of the wrapped builder, and no other.
	/// </summary>
	[Fact]
	public void OwnerWorkerBuilder_AddEntityDispatcherMiddleware_ForwardsToTheEntityPipeline()
	{
		// Arrange
		OwnerRecordingWorkerBuilder inner = new(new ServiceCollection());
		ContributedStepsWorkerBuilderExtensions.OwnerWorkerBuilder wrapper = new(inner, "Lab.Steps");

		// Act
		IWorkflowWorkerBuilder returned = wrapper.AddEntityDispatcherMiddleware(static (_, next) => next());

		// Assert
		Assert.Same(wrapper, returned);
		Assert.Equal((0, 0, 1), (inner.WorkflowMiddleware, inner.StepMiddleware, inner.EntityMiddleware));
	}
}
