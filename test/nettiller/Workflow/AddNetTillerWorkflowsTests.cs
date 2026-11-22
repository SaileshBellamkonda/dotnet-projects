// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// The repeat of the registration of the NetTiller workflows: a second call on one worker builder registers nothing, a call that threw before it registered anything leaves no mark, and another builder still registers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddNetTillerWorkflowsTests
{
	// The workflows that the verb registers, by name and version: a fixed list, written out so that a workflow that is added or dropped fails the test on purpose.
	private static readonly string[] _registered =
	[
		"NetTiller/Config/Backup@V2",
		"NetTiller/Config/Push@V2",
		"NetTiller/Device/RunCommands@V2",
		"NetTiller/Device/WaitUntilReachable@V2",
		"NetTiller/Fleet/Backup@V2",
		"NetTiller/Fleet/Push@V2",
		"NetTiller/Fleet/RunCommands@V2",
		"NetTiller/Fleet/ScheduledBackup@V2",
		"NetTiller/Port/Down@V2",
	];

	private static string[] Sorted(CountingWorkerBuilder builder) => [.. builder.Workflows.Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that a second call on one builder registers nothing: the builder holds each of the nine workflows once, and the call returns the builder.
	/// </summary>
	[Fact]
	public void AddNetTillerWorkflows_CalledTwiceOnOneBuilder_RegistersTheWorkflowsOnce()
	{
		// Arrange
		CountingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddNetTillerWorkflows();
		IWorkflowWorkerBuilder returned = builder.AddNetTillerWorkflows();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(_registered, Sorted(builder));
	}

	/// <summary>
	/// Verifies that a call that threw before it registered anything leaves no mark behind: the engine refuses the first workflow of a first call, and a second call on the same builder then registers all nine.
	/// </summary>
	[Fact]
	public void AddNetTillerWorkflows_AfterACallThatThrew_RegistersAllTheWorkflows()
	{
		// Arrange
		CountingWorkerBuilder builder = new(new ServiceCollection())
		{
			FailNextWorkflow = new InvalidOperationException("The engine refuses the registration."),
		};

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddNetTillerWorkflows());
		_ = builder.AddNetTillerWorkflows();

		// Assert
		Assert.Equal("The engine refuses the registration.", refused.Message);
		Assert.Equal(_registered, Sorted(builder));
	}

	/// <summary>
	/// Verifies that the mark is per worker builder: two builders, as two worker keys of <c>AddWorkflowWorker</c> have, each take the nine workflows.
	/// </summary>
	[Fact]
	public void AddNetTillerWorkflows_OnTwoBuilders_RegistersTheWorkflowsWithEach()
	{
		// Arrange
		ServiceCollection services = new();
		CountingWorkerBuilder first = new(services);
		CountingWorkerBuilder second = new(services);

		// Act
		_ = first.AddNetTillerWorkflows();
		_ = second.AddNetTillerWorkflows();
		_ = first.AddNetTillerWorkflows();

		// Assert
		Assert.Equal(_registered, Sorted(first));
		Assert.Equal(_registered, Sorted(second));
	}

	/// <summary>
	/// Verifies, on the real worker builder and a real worker, that a second call leaves a worker that builds: the engine refuses a name and version that is registered twice when the worker is built, and the second
	/// call must not register all nine again.
	/// </summary>
	[Fact]
	public async Task AddNetTillerWorkflows_CalledTwiceForOneWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(StoreProxy.Create());
		services.AddWorkflowWorker(builder => builder.AddNetTillerWorkflows());
		services.AddWorkflowWorker(builder => builder.AddNetTillerWorkflows());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
	}

	// A worker builder that keeps every workflow that is registered, with a repeat of one kept as a repeat (the harness builder of the replay tests keeps a dictionary, which hides it), and that can refuse one registration.
	private sealed class CountingWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
	{
		public List<string> Workflows { get; } = [];

		public Exception? FailNextWorkflow { get; set; }

		public IServiceCollection Services { get; } = services;

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
		{
			if (FailNextWorkflow is { } failure)
			{
				FailNextWorkflow = null;
				throw failure;
			}

			Workflows.Add($"{name}@{version}");
			return this;
		}

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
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
