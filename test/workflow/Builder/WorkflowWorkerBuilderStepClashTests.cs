// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves that a step registered on behalf of a named owner is refused at the call when its name and version repeat a registration, with both owners named, and that the registrations without an owner
/// keep failing when the worker is built, as they always did.
/// </summary>
/// <remarks>
/// The member under test is the overload of <see cref="IWorkflowWorkerBuilder.AddStep(Func{IServiceProvider, StepDefinition}, string, string, string)"/> that takes an owner; the tests call it through the
/// interface, where it is declared, so they also hold for an implementation that does not override it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests are about the interface that declares the member.")]
public sealed class WorkflowWorkerBuilderStepClashTests
{
	private const string LAB_THEN_PROBE = "The step 'Lab/Echo' (version 'V1') is registered twice: by the package 'Lab.Steps' and by the package 'Probe.Steps'. Rename one of them, or register only one.";

	private const string LAB_THEN_THIRD = "The step 'Lab/Echo' (version 'V1') is registered twice: by the package 'Lab.Steps' and by the package 'Third.Steps'. Rename one of them, or register only one.";

	private const string LAB_THEN_UNOWNED = "The step 'Lab/Echo' (version 'V1') is registered twice: by the package 'Lab.Steps' and by a registration that named no package. Rename one of them, or register only one.";

	private const string UNOWNED_THEN_LAB = "The step 'Lab/Echo' (version 'V1') is registered twice: by a registration that named no package and by the package 'Lab.Steps'. Rename one of them, or register only one.";

	private static readonly Func<IServiceProvider, StepDefinition> _unused = static _ => throw new NotSupportedException("The factory is never called: nothing here dispatches.");

	private static IWorkflowWorkerBuilder NewBuilder() => new WorkflowWorkerBuilder(new ServiceCollection());

	/// <summary>
	/// Verifies that the second registration of one name and version by two owners throws at that call and that the message names both owners, the first one first.
	/// </summary>
	[Fact]
	public void AddStep_TwoOwnersForOneNameAndVersion_ThrowsAtTheSecondCallNamingBothOwners()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps"));

		// Assert
		Assert.Equal(LAB_THEN_PROBE, clash.Message);
	}

	/// <summary>
	/// Verifies that an owner repeating its own registration is refused too: the engine cannot tell a repeat from a clash, and the message then names the one owner twice.
	/// </summary>
	[Fact]
	public void AddStep_OneOwnerTwice_ThrowsAtTheSecondCall()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps"));

		// Assert
		Assert.Equal("The step 'Lab/Echo' (version 'V1') is registered twice: by the package 'Lab.Steps' and by the package 'Lab.Steps'. Rename one of them, or register only one.", clash.Message);
	}

	/// <summary>
	/// Verifies that a registration without an owner (the host's own call) that repeats an owned one is refused at the host's call, naming the owner and saying that the call named no package.
	/// </summary>
	[Fact]
	public void AddStep_ARegistrationWithoutAnOwnerAfterAnOwnedOne_ThrowsNamingTheOwnerAndTheUnnamedCaller()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1"));

		// Assert
		Assert.Equal(LAB_THEN_UNOWNED, clash.Message);
	}

	/// <summary>
	/// Verifies the reverse order: an owned registration that repeats one made without an owner is refused at the owned call, naming the owner as the second party.
	/// </summary>
	[Fact]
	public void AddStep_AnOwnedRegistrationAfterOneWithoutAnOwner_ThrowsNamingTheUnnamedCallerAndTheOwner()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1");

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps"));

		// Assert
		Assert.Equal(UNOWNED_THEN_LAB, clash.Message);
	}

	/// <summary>
	/// Verifies that two registrations without an owner are not refused at the call, so what the engine accepted before the owner overload existed is still accepted.
	/// </summary>
	[Fact]
	public void AddStep_TwoRegistrationsWithoutAnOwner_DoNotThrowAtTheCall()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1");

		// Act
		Exception? thrown = Record.Exception(() => builder.AddStep(_unused, "Lab/Echo", "V1"));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that two registrations without an owner still fail when the worker is built, with the unchanged message that names no package.
	/// </summary>
	[Fact]
	public void Build_TwoRegistrationsWithoutAnOwner_StillFailsWhenTheWorkerIsBuilt()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		services.AddWorkflowWorker(builder =>
		{
			_ = builder.AddStep(_unused, "Lab/Echo", "V1");
			_ = builder.AddStep(_unused, "Lab/Echo", "V1");
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<WorkflowWorker>());

		// Assert
		Assert.Equal("A StepDefinition named 'Lab/Echo' (version 'V1') is already registered.", failure.Message);
	}

	/// <summary>
	/// Verifies that a different version, or a different name, under the same owner or another is no clash.
	/// </summary>
	/// <param name="name">The name of the second registration.</param>
	/// <param name="version">The version of the second registration.</param>
	/// <param name="owner">The owner of the second registration.</param>
	[Theory]
	[InlineData("Lab/Echo", "V2", "Lab.Steps")]
	[InlineData("Lab/Echo", "V2", "Probe.Steps")]
	[InlineData("Lab/Other", "V1", "Lab.Steps")]
	[InlineData("Lab/Other", "V1", "Probe.Steps")]
	[InlineData("lab/echo", "V1", "Probe.Steps")]
	[InlineData("Lab/Echo", "v1", "Probe.Steps")]
	public void AddStep_ANameOrAVersionThatDiffers_IsNoClash(string name, string version, string owner)
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");

		// Act
		Exception? thrown = Record.Exception(() => builder.AddStep(_unused, name, version, owner));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that the overload without an owner refuses a missing factory before it claims the name: the refusal leaves the name and version free, so an owner can register it afterwards.
	/// </summary>
	[Fact]
	public void AddStep_WithoutAFactoryAndWithoutAnOwner_ThrowsAndLeavesTheNameAndVersionFree()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddStep(null!, "Lab/Echo", "V1"));
		Exception? later = Record.Exception(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps"));

		// Assert
		Assert.Equal("factory", refused.ParamName);
		Assert.Null(later);
	}

	/// <summary>
	/// Verifies that the overload with an owner refuses a missing factory before it claims the name: the refusal leaves the name and version free, so another owner can register it afterwards.
	/// </summary>
	[Fact]
	public void AddStep_WithoutAFactoryAndWithAnOwner_ThrowsAndLeavesTheNameAndVersionFree()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddStep(null!, "Lab/Echo", "V1", "Lab.Steps"));
		Exception? later = Record.Exception(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps"));

		// Assert
		Assert.Equal("factory", refused.ParamName);
		Assert.Null(later);
	}

	/// <summary>
	/// Verifies that a refused registration leaves the first owner in place: a third owner is told about the first one, not about the one that was refused.
	/// </summary>
	[Fact]
	public void AddStep_AfterARefusedRegistration_ANewClashStillNamesTheFirstOwner()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");
		_ = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps"));

		// Act
		InvalidOperationException again = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Third.Steps"));

		// Assert
		Assert.Equal(LAB_THEN_THIRD, again.Message);
	}

	/// <summary>
	/// Verifies that a refused registration adds no step: the worker still builds, because only the first registration of the name and version reached it.
	/// </summary>
	[Fact]
	public void AddStep_ARefusedRegistration_IsNotAddedToTheWorker()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		services.AddWorkflowWorker(builder =>
		{
			_ = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");
			_ = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps"));
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
	}

	/// <summary>
	/// Verifies the clash across two calls of <c>AddWorkflowWorker</c> for one key, which share one builder: the second owner is refused inside its own call, at start-up, long before the worker is built.
	/// </summary>
	[Fact]
	public void AddWorkflowWorker_TwoCallsWithOneNameAndVersionOfTwoOwners_ThrowsInTheSecondCall()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder => builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps"));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddWorkflowWorker(builder => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps")));

		// Assert
		Assert.Equal(LAB_THEN_PROBE, clash.Message);
	}

	/// <summary>
	/// Verifies that each worker key has a builder of its own, so the same name and version of two owners on two keys is no clash.
	/// </summary>
	[Fact]
	public void AddWorkflowWorker_TheSameNameAndVersionOnTwoWorkerKeys_IsNoClash()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder => builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps"), serviceKey: "east");

		// Act
		Exception? thrown = Record.Exception(() => services.AddWorkflowWorker(builder => builder.AddStep(_unused, "Lab/Echo", "V1", "Probe.Steps"), serviceKey: "west"));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that a blank owner is refused, by the builder and by the default of the interface alike.
	/// </summary>
	/// <param name="owner">An owner that is not a name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddStep_WithABlankOwner_ThrowsAnArgumentException(string owner)
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();
		IWorkflowWorkerBuilder bare = new MinimalBuilder();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", owner));
		ArgumentException refusedByDefault = Assert.Throws<ArgumentException>(() => bare.AddStep(_unused, "Lab/Echo", "V1", owner));

		// Assert
		Assert.Equal("owner", refused.ParamName);
		Assert.Equal("owner", refusedByDefault.ParamName);
	}

	/// <summary>
	/// Verifies that a missing owner is refused as a missing argument.
	/// </summary>
	[Fact]
	public void AddStep_WithoutAnOwner_ThrowsAnArgumentNullException()
	{
		// Arrange
		IWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => builder.AddStep(_unused, "Lab/Echo", "V1", null!));

		// Assert
		Assert.Equal("owner", refused.ParamName);
	}

	/// <summary>
	/// Verifies the default of the interface: an implementation that knows only the overload without an owner receives the registration through it, with the same factory, name and version, and is returned for chaining.
	/// </summary>
	[Fact]
	public void AddStep_OnAnImplementationThatKnowsNoOwners_RegistersThroughTheOverloadWithoutAnOwner()
	{
		// Arrange
		MinimalBuilder minimal = new();
		IWorkflowWorkerBuilder builder = minimal;

		// Act
		IWorkflowWorkerBuilder returned = builder.AddStep(_unused, "Lab/Echo", "V1", "Lab.Steps");

		// Assert
		Assert.Same(minimal, returned);
		(Func<IServiceProvider, StepDefinition> factory, string name, string version) = Assert.Single(minimal.Steps);
		Assert.Same(_unused, factory);
		Assert.Equal("Lab/Echo", name);
		Assert.Equal("V1", version);
	}

	// An implementation that knows nothing of owners: it records the steps it is given and ignores the rest.
	private sealed class MinimalBuilder : IWorkflowWorkerBuilder
	{
		public List<(Func<IServiceProvider, StepDefinition> Factory, string Name, string Version)> Steps { get; } = [];

		public IServiceCollection Services { get; } = new ServiceCollection();

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
		{
			Steps.Add((factory, name, version));
			return this;
		}

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
	}
}
