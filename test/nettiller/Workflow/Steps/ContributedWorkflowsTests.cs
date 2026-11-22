// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of <see cref="ContributedWorkflowsWorkerBuilderExtensions.AddContributedWorkflows"/>: a package registers its workflows once for a builder, a clash with another package is refused at the call with both packages named, and a
/// refused call registers nothing.
/// </summary>
/// <remarks>
/// The packages are the pack <c>Lab</c> (owner <c>Lab.Workflows</c>) and the pack <c>Probe</c> (owner <c>Probe.Workflows</c>). The recording builder shows what reaches the engine, and a real worker builder shows what the engine itself refuses.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The sample workflows are registered by their type and never created.")]
public sealed class ContributedWorkflowsTests
{
	private const string LAB = "Lab";

	private const string LAB_OWNER = "Lab.Workflows";

	private const string PROBE = "Probe";

	private const string PROBE_OWNER = "Probe.Workflows";

	private static string Twice(string name, string first, string second)
		=> $"The workflow '{name}' (version 'V1') is contributed twice: by the package '{first}' and by the package '{second}'. Rename one of them, or register only one.";

	private static string[] Registered(RecordingStepWorkerBuilder builder) => [.. builder.Workflows.Select(static workflow => $"{workflow.Name}@{workflow.Version}")];

	#region Registration

	/// <summary>
	/// Verifies that each class is registered with the engine under the name and version of its own attribute, in the order of the call, and that the call returns the builder.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_RegistersEachClassUnderItsAttribute_AndReturnsTheBuilder()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		IWorkflowWorkerBuilder returned = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow), typeof(LabNightlyFlow));

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(["Lab/Flow@V1", "Lab/Nightly/Flow@V2"], Registered(builder));
	}

	/// <summary>
	/// Verifies that the second call for the same class on one builder registers nothing with the engine, and returns the builder as the first did.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_CalledTwiceForOneClass_RegistersItOnce()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Act
		IWorkflowWorkerBuilder returned = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(["Lab/Flow@V1"], Registered(builder));
	}

	/// <summary>
	/// Verifies that a class that is named twice in one call, and a class that an earlier call registered, register once, while a class that is new in the same call registers.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithAClassTwiceAndAClassOfAnEarlierCall_RegistersEachClassOnce()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Act
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow), typeof(LabNightlyFlow), typeof(LabNightlyFlow));

		// Assert
		Assert.Equal(["Lab/Flow@V1", "Lab/Nightly/Flow@V2"], Registered(builder));
	}

	/// <summary>
	/// Verifies that the marker is per worker builder: a second builder of one collection, as a second worker key of <c>AddWorkflowWorker</c> has, takes the workflows again.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_OnTwoBuildersOfOneCollection_RegistersWithEachBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingStepWorkerBuilder first = new(services);
		RecordingStepWorkerBuilder second = new(services);

		// Act
		_ = first.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));
		_ = second.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));
		_ = first.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Assert
		Assert.Equal(["Lab/Flow@V1"], Registered(first));
		Assert.Equal(["Lab/Flow@V1"], Registered(second));
	}

	/// <summary>
	/// Verifies, on the real worker builder and a real worker, that a repeat leaves a worker that builds: the engine refuses a name and version that is registered twice when the worker is built.
	/// </summary>
	[Fact]
	public async Task AddContributedWorkflows_CalledTwiceForOneWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(StoreProxy.Create());
		services.AddWorkflowWorker(builder => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow)));
		services.AddWorkflowWorker(builder => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
	}

	#endregion

	#region Clashes

	/// <summary>
	/// Verifies that two packages that claim one name and version on one builder fail at the second call, with both packages named, and that the second package registers nothing.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WhenAnotherPackageHoldsTheName_FailsAtTheCallNamingBothPackages()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddContributedWorkflows(LAB, PROBE_OWNER, typeof(LabFlowTwin)));

		// Assert
		Assert.Equal("The pack 'Lab' is registered by the package 'Lab.Workflows' and cannot also be registered by the package 'Probe.Workflows'.", clash.Message);
		Assert.Equal(["Lab/Flow@V1"], Registered(builder));
	}

	/// <summary>
	/// Verifies that one package that registers two classes of one name and version in two calls is refused at the second call, naming the package twice, and that no class of the second call is registered, the one before the refused class included.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WhenAnEarlierCallOfThePackageHoldsTheName_FailsAtTheCallNamingThePackageTwice()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabNightlyFlow), typeof(LabFlowTwin)));

		// Assert
		Assert.Equal(Twice("Lab/Flow", LAB_OWNER, LAB_OWNER), clash.Message);
		Assert.Equal(["Lab/Flow@V1"], Registered(builder));
	}

	/// <summary>
	/// Verifies that two classes of one call that claim one name and version are refused naming the package twice, and that the class before them in the call is not registered either.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithTwoClassesOfOneNameInOneCall_FailsAndRegistersNothing()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabNightlyFlow), typeof(LabFlow), typeof(LabFlowTwin)));

		// Assert
		Assert.Equal(Twice("Lab/Flow", LAB_OWNER, LAB_OWNER), clash.Message);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that a call that is refused part way through its classes registers none of them and records nothing, so that the same call without the refused class registers all that remain.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WhenALaterClassIsOutsideThePack_RegistersNothingAndALaterCallRegisters()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow), typeof(ProbeFlow)));
		string[] afterTheRefusal = Registered(builder);
		_ = builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.Empty(afterTheRefusal);
		Assert.Equal(["Lab/Flow@V1"], Registered(builder));
	}

	/// <summary>
	/// Verifies that a workflow of the same name and version that the host registered with its own call is not found by the helper, which cannot read the builder, and that the engine refuses the pile when the worker is built, naming no package.
	/// </summary>
	[Fact]
	public async Task AddContributedWorkflows_WhenTheHostRegisteredTheName_IsRefusedByTheEngineWhenTheWorkerIsBuilt()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(StoreProxy.Create());
		services.AddWorkflowWorker(builder => builder
			.AddWorkflow(static _ => new LabFlow(), "Lab/Flow", "V1")
			.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<WorkflowWorker>());

		// Assert
		Assert.Equal("A WorkflowDefinition named 'Lab/Flow' (version 'V1') is already registered.", refused.Message);
	}

	#endregion

	#region Name policy and classes

	/// <summary>
	/// Verifies that a name outside the pack is refused with the position of the name, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithANameOutsideThePack_IsRefusedAndRegistersNothing()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedWorkflows(PROBE, PROBE_OWNER, typeof(LabFlow)));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.StartsWith("The name at position 0 of the list is refused.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that a pack that first-party work reserves is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithAReservedPack_IsRefusedAndRegistersNothing()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedWorkflows("ITSM", LAB_OWNER, typeof(ItsmFlow)));

		// Assert
		Assert.Equal("pack", refused.ParamName);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that an owner that is not in the name grammar is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithAnOwnerOutsideTheGrammar_IsRefusedAndRegistersNothing()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedWorkflows(LAB, "not an owner", typeof(LabFlow)));

		// Assert
		Assert.Equal("owner", refused.ParamName);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that a class that the engine would not run under the name that it declares is refused with a fixed text, and that nothing is registered: an abstract class, a class that is not a workflow, a class without an attribute, and a
	/// class that only inherits one.
	/// </summary>
	/// <param name="kind">Which class.</param>
	/// <param name="message">The text that is expected.</param>
	[Theory]
	[InlineData("abstract", "The workflow type must be a concrete class.")]
	[InlineData("notAWorkflow", "The type is not a workflow: it does not derive from WorkflowDefinition.")]
	[InlineData("noAttribute", "The workflow type must carry its own [Workflow] attribute with a name and a version; an attribute that only a base class carries does not count.")]
	[InlineData("inherited", "The workflow type must carry its own [Workflow] attribute with a name and a version; an attribute that only a base class carries does not count.")]
	[InlineData("noName", "The [Workflow] attribute of the type must hold a name and a version.")]
	[InlineData("noVersion", "The [Workflow] attribute of the type must hold a name and a version.")]
	public void AddContributedWorkflows_WithAClassTheEngineWouldNotRunUnderItsName_IsRefusedAndRegistersNothing(string kind, string message)
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		Type type = kind switch
		{
			"abstract" => typeof(AbstractFlow),
			"notAWorkflow" => typeof(NotAFlow),
			"noAttribute" => typeof(UnannotatedFlow),
			"inherited" => typeof(InheritingFlow),
			"noVersion" => typeof(VersionlessFlow),
			_ => typeof(NamelessFlow),
		};

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow), type));

		// Assert
		Assert.Equal(message, refused.Message);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that an empty list of classes is refused, and that the text does not need a class to be named.
	/// </summary>
	[Fact]
	public void AddContributedWorkflows_WithNoClass_IsRefused()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddContributedWorkflows(LAB, LAB_OWNER));

		// Assert
		Assert.Equal("workflowTypes", refused.ParamName);
		Assert.Equal("At least one workflow class is required. (Parameter 'workflowTypes')", refused.Message);
	}

	/// <summary>
	/// Verifies that each argument is checked first, whatever else is wrong with the call: a missing pack or owner is reported as missing although the list is empty, and a missing class is reported with the name of the list.
	/// </summary>
	/// <param name="argument">What is missing.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("builder", "builder")]
	[InlineData("pack", "pack")]
	[InlineData("owner", "owner")]
	[InlineData("types", "workflowTypes")]
	[InlineData("type", "workflowTypes")]
	public void AddContributedWorkflows_WithANullArgument_Throws(string argument, string parameter)
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => _ = argument switch
		{
			"builder" => ContributedWorkflowsWorkerBuilderExtensions.AddContributedWorkflows(null!, LAB, LAB_OWNER, typeof(LabFlow)),
			"pack" => builder.AddContributedWorkflows(null!, LAB_OWNER),
			"owner" => builder.AddContributedWorkflows(LAB, null!),
			"types" => builder.AddContributedWorkflows(LAB, LAB_OWNER, null!),
			_ => builder.AddContributedWorkflows(LAB, LAB_OWNER, typeof(LabFlow), null!),
		});

		// Assert
		Assert.Equal(parameter, thrown.ParamName);
		Assert.Empty(builder.Workflows);
	}

	#endregion

	#region Samples

	[Workflow(Name = "Lab/Flow", Version = "V1")]
	private sealed class LabFlow : SampleFlow;

	[Workflow(Name = "Lab/Flow", Version = "V1")]
	private sealed class LabFlowTwin : SampleFlow;

	[Workflow(Name = "Lab/Nightly/Flow", Version = "V2")]
	private sealed class LabNightlyFlow : SampleFlow;

	[Workflow(Name = "Probe/Flow", Version = "V1")]
	private sealed class ProbeFlow : SampleFlow;

	[Workflow(Name = "ITSM/Flow", Version = "V1")]
	private sealed class ItsmFlow : SampleFlow;

	[Workflow(Name = "Lab/Abstract", Version = "V1")]
	private abstract class AbstractFlow : SampleFlow;

	[Workflow(Name = "Lab/NotOne", Version = "V1")]
	private sealed class NotAFlow;

	private sealed class UnannotatedFlow : SampleFlow;

	[Workflow(Name = "Lab/Base", Version = "V1")]
	private class BaseFlow : SampleFlow;

	private sealed class InheritingFlow : BaseFlow;

	[Workflow(Name = null!, Version = "V1")]
	private sealed class NamelessFlow : SampleFlow;

	[Workflow(Name = "Lab/Versionless", Version = null!)]
	private sealed class VersionlessFlow : SampleFlow;

	private abstract class SampleFlow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	// A store that is never called: the worker is only built, never started.
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class StoreProxy : DispatchProxy
	{
		public static IWorkflowStore Create() => DispatchProxy.Create<IWorkflowStore, StoreProxy>();

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException("The store is never called: the worker is only built.");
	}

	#endregion
}
