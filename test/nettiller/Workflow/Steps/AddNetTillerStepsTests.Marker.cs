// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// The repeat of the registration of the steps: a second call for one credential domain on one worker builder registers nothing, and the other cases (another domain, a blank domain, another builder) still register.
/// </summary>
public sealed partial class AddNetTillerStepsTests
{
	private static string[] StepNames(RecordingStepWorkerBuilder builder) => [.. builder.Steps.Select(static step => step.Name).Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that a second call of the registration for the default domain on one builder registers nothing: the builder holds each of the eleven steps once.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_CalledTwiceForTheDefaultDomain_RegistersTheStepsOnce()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddNetTillerSteps();
		_ = builder.AddNetTillerSteps();

		// Assert
		Assert.Equal(11, builder.Steps.Count);
		Assert.Equal(11, StepNames(builder).Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that a second call for one service key registers nothing, and that every step of the key carries it as the prefix.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_CalledTwiceForOneServiceKey_RegistersTheStepsOnce()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddNetTillerSteps("east");
		_ = builder.AddNetTillerSteps("east");

		// Assert
		Assert.Equal(11, builder.Steps.Count);
		Assert.All(builder.Steps, static step => Assert.StartsWith("east/NetTiller/", step.Name, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a blank service key is no key, as it is for the Core registration: the call with a blank key after the call without one registers nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_WithABlankServiceKeyAfterTheDefaultDomain_RegistersNothing()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = builder.AddNetTillerSteps();

		// Act
		_ = builder.AddNetTillerSteps("  ");

		// Assert
		Assert.Equal(11, builder.Steps.Count);
	}

	/// <summary>
	/// Verifies that a blank service key is no key when it comes first too: the call with a blank key registers the steps under the names of the default domain, and the call without a key after it registers nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_WithABlankServiceKeyBeforeTheDefaultDomain_RegistersTheStepsOnceUnderTheDefaultNames()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddNetTillerSteps("  ");
		_ = builder.AddNetTillerSteps();

		// Assert
		Assert.Equal(11, builder.Steps.Count);
		Assert.All(builder.Steps, static step => Assert.StartsWith("NetTiller/", step.Name, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a call that threw before it registered anything leaves no mark behind: the engine refuses the first step of a first call, and a second call for the same domain then registers all eleven steps.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_AfterACallThatThrew_RegistersAllTheSteps()
	{
		// Arrange
		OwnerRecordingWorkerBuilder builder = new(new ServiceCollection())
		{
			FailNextUnownedStep = new InvalidOperationException("The engine refuses the registration."),
		};

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddNetTillerSteps());
		_ = builder.AddNetTillerSteps();

		// Assert
		Assert.Equal("The engine refuses the registration.", refused.Message);
		Assert.Equal(11, builder.UnownedSteps.Count);
	}

	/// <summary>
	/// Verifies that the mark is per service key: two keys on one builder register eleven steps each under their own prefix, and a repeat of either adds nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_ForTwoServiceKeys_RegistersEachKeyOnce()
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddNetTillerSteps("east");
		_ = builder.AddNetTillerSteps("west");
		_ = builder.AddNetTillerSteps("east");

		// Assert
		Assert.Equal(22, builder.Steps.Count);
		Assert.Equal(11, builder.Steps.Count(static step => step.Name.StartsWith("east/NetTiller/", StringComparison.Ordinal)));
		Assert.Equal(11, builder.Steps.Count(static step => step.Name.StartsWith("west/NetTiller/", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the mark is per worker builder: two builders, as two worker keys of <c>AddWorkflowWorker</c> have, each take the eleven steps of the default domain.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_OnTwoBuilders_RegistersTheStepsWithEach()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingStepWorkerBuilder first = new(services);
		RecordingStepWorkerBuilder second = new(services);

		// Act
		_ = first.AddNetTillerSteps();
		_ = second.AddNetTillerSteps();

		// Assert
		Assert.Equal(11, first.Steps.Count);
		Assert.Equal(11, second.Steps.Count);
	}

	/// <summary>
	/// Verifies, on the real worker builder and a real worker, that a second call for the default domain leaves a worker that builds: the engine refuses a name and version that is registered twice when the worker is built, and
	/// the second call must not register all eleven again.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_CalledTwiceForTheDefaultDomain_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(StoreProxy.Create());
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
	}

	// A store that is never called: the worker is only built, never started.
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class StoreProxy : DispatchProxy
	{
		public static IWorkflowStore Create() => DispatchProxy.Create<IWorkflowStore, StoreProxy>();

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException("The store is never called: the worker is only built.");
	}
}
