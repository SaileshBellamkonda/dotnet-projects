// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves what an author can say about a step or a workflow for the catalogue, what holds when they say nothing, that a builder written before steps could be described keeps working,
/// and that a step context can carry the name and version of the step that runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogAuthoringTests
{
	/// <summary>A step or a workflow that states nothing has no label, no description, and does not claim that its connections are marked.</summary>
	[Fact]
	public void Attributes_WithNameAndVersionOnly_StateNothingElse()
	{
		// Arrange and act
		StepAttribute step = new() { Name = "Echo", Version = "V1" };
		WorkflowAttribute workflow = new() { Name = "Echo", Version = "V1" };

		// Assert
		Assert.Null(step.Label);
		Assert.Null(step.Description);
		Assert.False(step.ConnectionsMarked);
		Assert.Null(workflow.Label);
		Assert.Null(workflow.Description);
		Assert.False(workflow.ConnectionsMarked);
	}

	/// <summary>What an author writes on the attribute is what a scan reads back from the method.</summary>
	[Fact]
	public void Attributes_WithEverythingStated_AreReadBackFromTheMethod()
	{
		// Arrange
		MethodInfo method = typeof(Annotated).GetMethod(nameof(Annotated.Send))!;

		// Act
		StepAttribute step = method.GetCustomAttribute<StepAttribute>()!;
		WorkflowAttribute workflow = method.GetCustomAttribute<WorkflowAttribute>()!;

		// Assert
		Assert.Equal(("Send a message", "Posts one message.", true), (step.Label, step.Description, step.ConnectionsMarked));
		Assert.Equal(("Notify", "Tells the on-call person.", true), (workflow.Label, workflow.Description, workflow.ConnectionsMarked));
	}

	/// <summary>A member that names a connection accepts any type of connection unless it says which one.</summary>
	[Fact]
	public void ConnectionNameAttribute_WithAndWithoutAType_KeepsTheTypeOrTheWildcard()
	{
		Assert.Equal("*", new ConnectionNameAttribute().ConnectionType);
		Assert.Equal("http", new ConnectionNameAttribute("http").ConnectionType);
	}

	/// <summary>Both marks go on a property or on a parameter, and nowhere else.</summary>
	/// <param name="mark">The attribute type.</param>
	[Theory]
	[InlineData(typeof(SecretValueAttribute))]
	[InlineData(typeof(ConnectionNameAttribute))]
	public void Marks_TargetPropertiesAndParameters(Type mark)
	{
		ArgumentNullException.ThrowIfNull(mark);

		AttributeUsageAttribute usage = mark.GetCustomAttribute<AttributeUsageAttribute>()!;

		Assert.Equal(AttributeTargets.Property | AttributeTargets.Parameter, usage.ValidOn);
	}

	/// <summary>A builder that does not override the member accepts a description, ignores it and stays usable for chaining.</summary>
	[Fact]
	public void DescribeStep_OnABuilderThatDoesNotOverrideIt_ReturnsThatBuilder()
	{
		IWorkflowWorkerBuilder builder = new RecordingNothingBuilder();

		IWorkflowWorkerBuilder returned = builder.DescribeStep(new WorkflowStepDescriptor { Name = "Echo", Version = "V1" });

		Assert.Same(builder, returned);
	}

	/// <summary>The default member still refuses no description, as the one for a definition does.</summary>
	[Fact]
	public void DescribeStep_WithoutADescriptor_Throws()
	{
		IWorkflowWorkerBuilder builder = new RecordingNothingBuilder();

		Assert.Throws<ArgumentNullException>("descriptor", () => builder.DescribeStep(null!));
	}

	/// <summary>A step run by hand, as in a unit test, has no name or version; the dispatcher can give it both.</summary>
	[Fact]
	public void StepRunContext_CarriesTheStepNameAndVersionWhenGiven()
	{
		WorkflowInstanceId instance = new() { InstanceId = "instance-1", ExecutionId = "execution-1" };

		StepRunContext bare = new() { Instance = instance };
		StepRunContext named = new() { Instance = instance, StepName = "billing/Send", StepVersion = "V2" };

		Assert.Null(bare.StepName);
		Assert.Null(bare.StepVersion);
		Assert.Equal(("billing/Send", "V2"), (named.StepName, named.StepVersion));
	}

	/// <summary>A method that states everything both attributes hold.</summary>
	private static class Annotated
	{
		[Step(Name = "Send", Version = "V1", Label = "Send a message", Description = "Posts one message.", ConnectionsMarked = true)]
		[Workflow(Name = "Notify", Version = "V1", Label = "Notify", Description = "Tells the on-call person.", ConnectionsMarked = true)]
		public static void Send([ConnectionName("http")] string connection, [SecretValue] string token)
		{
		}
	}

	/// <summary>An implementation of the builder from before steps could be described: it has no <c>DescribeStep</c> of its own.</summary>
	private sealed class RecordingNothingBuilder : IWorkflowWorkerBuilder
	{
		public IServiceCollection Services => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version) => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => throw new NotSupportedException();

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => throw new NotSupportedException();
	}
}
