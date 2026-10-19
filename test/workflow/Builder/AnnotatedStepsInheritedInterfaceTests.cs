// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves that the steps an interface inherits are registered with those it declares, each once, and that a scan of an
/// assembly registers a step through the interface that declares it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnnotatedStepsInheritedInterfaceTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private interface IRootSteps
	{
		[Step(Name = "Root", Version = "1")]
		Task<string> RootAsync(string name);
	}

	private interface ILeftSteps : IRootSteps
	{
		[Step(Name = "Left", Version = "1")]
		Task<string> LeftAsync(string name);
	}

	private interface IRightSteps : IRootSteps
	{
		[Step(Name = "Right", Version = "1")]
		Task<string> RightAsync(string name);
	}

	private interface IBothSteps : ILeftSteps, IRightSteps;

	private interface IGenericSteps<T>
	{
		[Step(Name = "Generic", Version = "1")]
		Task<T> GenericAsync(T value);
	}

	private interface IClosedSteps : IGenericSteps<string>;

	[Fact]
	public async Task AnInheritedStep_CalledThroughTheStepClient_IsRunByTheWorker()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new();
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(store);
		services.AddSingleton<ILeftSteps>(new LeftSteps());
		services.AddWorkflowWorker(builder => builder
			.AddWorkflow(_ => new CallsTheInheritedStep(), "Caller", "1")
			.AddAnnotatedStepsFromInterface<ILeftSteps>());
		await using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowInstanceId instance = new() { InstanceId = "wf-1", ExecutionId = "ex-1" };
		store.EnqueueWorkflow(new WorkflowClaim
		{
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId,
			ExecutionCreatedAt = DateTime.UtcNow.AddMinutes(-1),
			LockToken = "tok-1",
			LockedUntil = DateTime.UtcNow.AddMinutes(10),
			Messages =
			[
				new WorkflowMessageEnvelope
				{
					MessageId = "m-1",
					Payload = Json(new WorkflowMessage
					{
						Event = new ExecutionStartedRecord { EventId = -1, Name = "Caller", Version = "1", Input = "{}", Instance = instance },
						Instance = instance,
					}),
				},
			],
		});

		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			WorkflowStoreCheckpoint checkpoint = await store.CheckpointFor("wf-1").WaitAsync(_timeout, ct).ConfigureAwait(true);
			store.EnqueueStep(new StepClaim
			{
				MessageId = "step-1",
				InstanceId = instance.InstanceId,
				ExecutionId = instance.ExecutionId,
				LockToken = "tok-2",
				LockedUntil = DateTime.UtcNow.AddMinutes(10),
				Payload = Assert.Single(checkpoint.StepMessages).Payload,
			});
			StepCompletion completion = await store.CompletionFor("step-1").WaitAsync(_timeout, ct).ConfigureAwait(true);

			WorkflowMessage response = (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!;
			Assert.Equal("\"root bob\"", Assert.IsType<StepCompletedRecord>(response.Event).Result);
		}
		finally
		{
			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData(null, "")]
	[InlineData("east", "east/")]
	public void AnInterface_RegistersItsStepsAndThoseOfEveryInterfaceItExtends_Once(string? serviceKey, string prefix)
	{
		RecordingBuilder builder = new();

		_ = builder.AddAnnotatedStepsFromInterface<IBothSteps>(serviceKey);

		Assert.Equal([$"{prefix}Left", $"{prefix}Right", $"{prefix}Root"], builder.Names);
		Assert.All(builder.ServicesAskedFor(), asked => Assert.Equal(typeof(IBothSteps), asked));
	}

	[Fact]
	public void AScanOfAnInterfaceAndTheOnesThatExtendIt_RegistersEachStepOnce_ThroughTheInterfaceThatDeclaresIt()
	{
		RecordingBuilder builder = new();

		_ = builder.AddAnnotatedFrom(new TypesAssembly(typeof(IBothSteps), typeof(ILeftSteps), typeof(IRootSteps), typeof(IRightSteps)));

		Assert.Equal(["Left", "Right", "Root"], builder.Names);
		Assert.Equal([typeof(ILeftSteps), typeof(IRightSteps), typeof(IRootSteps)], builder.ServicesAskedFor());
	}

	[Fact]
	public void AScanThatMeetsOnlyTheExtendingInterface_RegistersTheInheritedStepThroughIt()
	{
		RecordingBuilder builder = new();

		_ = builder.AddAnnotatedFrom(new TypesAssembly(typeof(IClosedSteps)));

		Assert.Equal(["Generic"], builder.Names);
		Assert.Equal([typeof(IClosedSteps)], builder.ServicesAskedFor());
	}

	/// <summary>An open generic interface has no service to run on; the one that closes it does.</summary>
	[Fact]
	public void AScanOfAGenericInterfaceAndTheOneThatClosesIt_RegistersTheStepOnce_ThroughTheClosingOne()
	{
		RecordingBuilder builder = new();

		_ = builder.AddAnnotatedFrom(new TypesAssembly(typeof(IGenericSteps<>), typeof(IClosedSteps)));

		Assert.Equal(["Generic"], builder.Names);
		Assert.Equal([typeof(IClosedSteps)], builder.ServicesAskedFor());
	}

	private static string Json(object value) => JsonPayloadSerializer.Default.Serialize(value)!;

	private sealed class LeftSteps : ILeftSteps
	{
		public Task<string> RootAsync(string name) => Task.FromResult($"root {name}");

		public Task<string> LeftAsync(string name) => Task.FromResult($"left {name}");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The engine deserializes the workflow's input into it.")]
	private sealed record Caller : BaseInput;

	private sealed record Answer : BaseResult;

	private sealed class CallsTheInheritedStep : WorkflowBase<Caller, Answer>
	{
		protected override async Task<Answer> ExecuteAsync(WorkflowRunContext context, Caller input)
		{
			// true: a workflow stays on the engine's own synchronization context.
			_ = await context.CreateClient<ILeftSteps>().RootAsync("bob").ConfigureAwait(true);
			return new Answer();
		}
	}

	/// <summary>Stands in for an assembly that defines only the given types.</summary>
	private sealed class TypesAssembly(params Type[] types) : Assembly
	{
		public override Type[] GetTypes() => types;
	}

	/// <summary>Records the steps registered, and which service each of them runs on.</summary>
	private sealed class RecordingBuilder : IWorkflowWorkerBuilder
	{
		private readonly List<(string Name, Func<IServiceProvider, StepDefinition> Factory)> _steps = [];

		public IReadOnlyList<string> Names => [.. _steps.Select(static step => step.Name).Order(StringComparer.Ordinal)];

		public IServiceCollection Services { get; } = new ServiceCollection();

		public List<Type> ServicesAskedFor()
		{
			RecordingServiceProvider provider = new();
			foreach ((_, Func<IServiceProvider, StepDefinition> factory) in _steps.OrderBy(static step => step.Name, StringComparer.Ordinal))
			{
				_ = factory(provider);
			}

			return provider.AskedFor;
		}

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
		{
			_steps.Add((name, factory));
			return this;
		}

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
	}

	private sealed class RecordingServiceProvider : IKeyedServiceProvider
	{
		public List<Type> AskedFor { get; } = [];

		public object? GetService(Type serviceType)
		{
			if (serviceType == typeof(IPayloadSerializer))
			{
				return null;
			}

			AskedFor.Add(serviceType);
			return new object();
		}

		public object? GetKeyedService(Type serviceType, object? serviceKey) => GetService(serviceType);

		public object GetRequiredKeyedService(Type serviceType, object? serviceKey) => GetService(serviceType)!;
	}
}
