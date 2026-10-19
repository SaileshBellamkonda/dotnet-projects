// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves that the <see cref="IPayloadSerializer"/> a host registers in dependency injection is the one every piece of
/// authored and hosted code uses for its payloads — and that it is never asked to touch the engine's own envelopes.
/// </summary>
/// <remarks>
/// <para>
/// The run tests drive a real <see cref="WorkflowWorker"/>, built by <c>AddWorkflowWorker</c> over a scripted store,
/// through one workflow turn, one step, one reflected <see cref="MethodStep"/> and one entity batch. The serializer
/// registered is a <see cref="RecordingPayloadSerializer"/> that <em>throws</em> if it is ever handed a
/// <see cref="WorkflowEvent"/> or a <see cref="WorkflowMessage"/>, so each run proves both halves of the contract at
/// once: the payload types reached the host's serializer, and the history events and message envelopes did not (a
/// claim whose envelopes went through it would never be checkpointed, and the test would time out).
/// </para>
/// <para>
/// Before the serializer became an injected interface, <c>WorkflowBase</c>, <c>StepBase</c> and <c>EntityBase</c>
/// each built their own <see cref="JsonPayloadSerializer"/>, <c>MethodStep</c> was registered without the container's
/// serializer, and the maintenance client was built with none — so none of these tests could pass.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PayloadSerializerInjectionTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task Worker_WorkflowBase_ReadsItsInputAndWritesItsOutputThroughTheRegisteredSerializer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		using ServiceProvider provider = BuildProvider(store, serializer, builder => builder.AddWorkflow(_ => new EchoWorkflow(), "Echo", "1"));
		WorkflowInstanceId instance = new() { InstanceId = "wf-1", ExecutionId = "ex-1" };
		store.EnqueueWorkflow(WorkflowClaimFor(instance, new ExecutionStartedRecord
		{
			EventId = -1,
			Name = "Echo",
			Version = "1",
			Input = Json(new EchoInput { Message = "hi" }),
			Instance = instance,
		}));

		WorkflowStoreCheckpoint checkpoint = await RunAsync(provider, store.CheckpointFor("wf-1"), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, checkpoint.State?.Status);
		EchoResult result = (EchoResult)JsonPayloadSerializer.Default.Deserialize(checkpoint.State?.Output, typeof(EchoResult))!;
		Assert.Equal("HI", result.Answer);
		Assert.Equal(1, serializer.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, serializer.SerializeCount(typeof(EchoResult)));
		AssertNoEnvelopeTypeReached(serializer);
		AssertHistoryIsTheEnginesOwnJson(checkpoint);
	}

	[Fact]
	public async Task Worker_StepBase_ReadsItsInputAndWritesItsResultThroughTheRegisteredSerializer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		using ServiceProvider provider = BuildProvider(store, serializer, builder => builder.AddStep(_ => new EchoStep(), "EchoStep", "1"));
		store.EnqueueStep(StepClaimFor("step-1", new StepScheduledRecord
		{
			EventId = 7,
			Name = "EchoStep",
			Version = "1",
			Input = Json(new EchoInput { Message = "hi" }),
		}));

		StepCompletion completion = await RunAsync(provider, store.CompletionFor("step-1"), ct).ConfigureAwait(true);

		StepCompletedRecord completed = Assert.IsType<StepCompletedRecord>(ResponseEvent(completion));
		Assert.Equal(7, completed.TaskScheduledId);
		Assert.Equal("HI", ((EchoResult)JsonPayloadSerializer.Default.Deserialize(completed.Result, typeof(EchoResult))!).Answer);
		Assert.Equal(1, serializer.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, serializer.SerializeCount(typeof(EchoResult)));
		AssertNoEnvelopeTypeReached(serializer);
	}

	[Fact]
	public async Task Worker_MethodStep_ReadsEachArgumentAndWritesItsResultThroughTheRegisteredSerializer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		using ServiceProvider provider = BuildProvider(
			store,
			serializer,
			builder => builder.AddAnnotatedStepsFromInterface<IGreetingSteps>(),
			services => services.AddSingleton<IGreetingSteps>(new Greeter()));
		store.EnqueueStep(StepClaimFor("step-1", new StepScheduledRecord
		{
			EventId = 3,
			Name = "Greet",
			Version = "1",
			Input = """["bob",2]""",
		}));

		StepCompletion completion = await RunAsync(provider, store.CompletionFor("step-1"), ct).ConfigureAwait(true);

		StepCompletedRecord completed = Assert.IsType<StepCompletedRecord>(ResponseEvent(completion));
		Assert.Equal("\"hi bob hi bob\"", completed.Result);
		Assert.Equal(1, serializer.DeserializeCount(typeof(string)));
		Assert.Equal(1, serializer.DeserializeCount(typeof(int)));
		Assert.Equal(1, serializer.SerializeCount(typeof(string)));
		AssertNoEnvelopeTypeReached(serializer);
	}

	[Fact]
	public async Task Worker_EntityBase_ReadsStateAndInputAndWritesStateAndReplyThroughTheRegisteredSerializer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		using ServiceProvider provider = BuildProvider(store, serializer, builder => builder.AddEntity(_ => new CounterEntity(), "counter"));
		WorkflowInstanceId instance = new() { InstanceId = "@counter@k", ExecutionId = "e-1" };

		// A non-null seed state, so the entity base actually deserializes it rather than short-circuiting on "does not exist yet".
		store.History =
		[
			new WorkflowHistoryEnvelope
			{
				SequenceNumber = 0,
				Payload = Json(new ExecutionStartedRecord { EventId = -1, Name = "counter", Version = string.Empty, Input = Json(new CounterState { Value = 10 }), Instance = instance }),
			},
		];
		store.EnqueueEntity(WorkflowClaimFor(instance, new EventRaisedRecord { EventId = -1, Name = "add", Input = Json(new AmountInput(5)) }));

		WorkflowStoreCheckpoint checkpoint = await RunAsync(provider, store.CheckpointFor("@counter@k"), ct).ConfigureAwait(true);

		Assert.NotNull(checkpoint);
		Assert.Equal(1, serializer.DeserializeCount(typeof(CounterState)));
		Assert.Equal(1, serializer.DeserializeCount(typeof(AmountInput)));
		Assert.Equal(1, serializer.SerializeCount(typeof(CounterState)));
		Assert.Equal(1, serializer.SerializeCount(typeof(CounterReply)));
		AssertNoEnvelopeTypeReached(serializer);
	}

	[Fact]
	public async Task Worker_HandsTheRegisteredSerializerToEveryDispatcher()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		using ServiceProvider provider = BuildProvider(
			new ScriptedWorkflowStore(),
			serializer,
			builder => builder
				.AddWorkflow(_ => new EchoWorkflow(), "Echo", "1")
				.AddStep(_ => new EchoStep(), "EchoStep", "1")
				.AddEntity(_ => new CounterEntity(), "counter"));
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			Assert.Same(serializer, worker.PayloadSerializer);
			Assert.Same(serializer, worker.CurrentWorkflowDispatcher!.PayloadSerializer);
			Assert.Same(serializer, worker.CurrentStepDispatcher!.PayloadSerializer);
			Assert.Same(serializer, worker.CurrentEntityDispatcher!.PayloadSerializer);
		}
		finally
		{
			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddWorkflowWorker_RegistersTheJsonDefault_ButAHostRegistrationWinsInEitherOrder(bool hostRegistersFirst)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		RecordingPayloadSerializer host = new();

		if (hostRegistersFirst)
		{
			services.AddSingleton<IPayloadSerializer>(host);
			services.AddWorkflowWorker();
		}
		else
		{
			services.AddWorkflowWorker();
			services.AddSingleton<IPayloadSerializer>(host);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(host, provider.GetRequiredService<IPayloadSerializer>());
		Assert.Same(host, provider.GetRequiredService<WorkflowWorker>().PayloadSerializer);
	}

	[Fact]
	public void AddWorkflowWorker_WithNoRegistration_RegistersTheSharedJsonDefault()
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		services.AddWorkflowWorker();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(JsonPayloadSerializer.Default, provider.GetRequiredService<IPayloadSerializer>());
		Assert.Same(JsonPayloadSerializer.Default, provider.GetRequiredService<WorkflowWorker>().PayloadSerializer);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddWorkflowClient_RegistersTheJsonDefault_ButAHostRegistrationWinsInEitherOrder(bool hostRegistersFirst)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		RecordingPayloadSerializer host = new();

		if (hostRegistersFirst)
		{
			services.AddSingleton<IPayloadSerializer>(host);
			services.AddWorkflowClient();
		}
		else
		{
			services.AddWorkflowClient();
			services.AddSingleton<IPayloadSerializer>(host);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(host, provider.GetRequiredService<IPayloadSerializer>());
	}

	[Fact]
	public void AddWorkflowClient_WithNoRegistration_RegistersTheSharedJsonDefault()
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		services.AddWorkflowClient();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(JsonPayloadSerializer.Default, provider.GetRequiredService<IPayloadSerializer>());
	}

	[Fact]
	public void AKeyedWorker_SharesTheNonKeyedSerializer()
	{
		// Deliberate: the serializer lookup is never keyed, so a multi-hub host that swaps its wire format swaps it everywhere.
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new ScriptedWorkflowStore());
		RecordingPayloadSerializer host = new();
		services.AddSingleton<IPayloadSerializer>(host);
		services.AddWorkflowWorker(serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(host, provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a").PayloadSerializer);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AddWorkflowMaintenanceSteps_BuildsItsClientWithTheRegisteredSerializer_InEitherRegistrationOrder(bool clientRegisteredFirst)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = new();
		ScriptedWorkflowStore store = new();
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(store);
		services.AddSingleton<IPayloadSerializer>(serializer);

		if (clientRegisteredFirst)
		{
			services.AddWorkflowClient();
			services.AddWorkflowWorker(builder => builder.AddWorkflowMaintenanceSteps());
		}
		else
		{
			// The maintenance steps TryAdd the client first here, so the client they build is the one the container keeps.
			services.AddWorkflowWorker(builder => builder.AddWorkflowMaintenanceSteps());
			services.AddWorkflowClient();
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();

		await client.StartWorkflowAsync("Payroll", null, new PayrollInput(10), ct).ConfigureAwait(true);

		Assert.Equal(1, serializer.SerializeCount(typeof(PayrollInput)));
		Assert.Single(store.Created);
	}

	[Fact]
	public async Task AddWorkflowMaintenanceSteps_KeyedClient_UsesTheNonKeyedSerializer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = new();
		ScriptedWorkflowStore store = new();
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", store);
		services.AddSingleton<IPayloadSerializer>(serializer);
		services.AddWorkflowWorker(builder => builder.AddWorkflowMaintenanceSteps("tenant-a"), serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowClient client = provider.GetRequiredKeyedService<WorkflowClient>("tenant-a");

		await client.StartWorkflowAsync("Payroll", null, new PayrollInput(10), ct).ConfigureAwait(true);

		Assert.Equal(1, serializer.SerializeCount(typeof(PayrollInput)));
	}

	private static ServiceProvider BuildProvider(
		ScriptedWorkflowStore store,
		IPayloadSerializer serializer,
		Action<IWorkflowWorkerBuilder> configure,
		Action<IServiceCollection>? configureServices = null)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(store);
		services.AddSingleton<IPayloadSerializer>(serializer);
		configureServices?.Invoke(services);
		services.AddWorkflowWorker(configure);

		return services.BuildServiceProvider();
	}

	/// <summary>Starts the container's worker, waits for the awaited store write, and stops the worker again.</summary>
	private static async Task<T> RunAsync<T>(ServiceProvider provider, Task<T> awaited, CancellationToken cancellationToken)
	{
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		await worker.StartAsync(cancellationToken).ConfigureAwait(true);
		try
		{
			return await awaited.WaitAsync(_timeout, cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		}
	}

	private static string Json(object value) => JsonPayloadSerializer.Default.Serialize(value)!;

	private static WorkflowClaim WorkflowClaimFor(WorkflowInstanceId instance, params WorkflowEvent[] events) => new()
	{
		InstanceId = instance.InstanceId,
		ExecutionId = instance.ExecutionId!,
		ExecutionCreatedAt = DateTime.UtcNow.AddMinutes(-1),
		LockToken = "tok-1",
		LockedUntil = DateTime.UtcNow.AddMinutes(10),
		Messages = [.. events.Select((workflowEvent, index) => new WorkflowMessageEnvelope
		{
			MessageId = $"m-{index}",
			Payload = Json(new WorkflowMessage { Event = workflowEvent, Instance = instance }),
		})],
	};

	private static StepClaim StepClaimFor(string messageId, StepScheduledRecord scheduled)
	{
		WorkflowInstanceId instance = new() { InstanceId = "wf-1", ExecutionId = "ex-1" };
		return new StepClaim
		{
			MessageId = messageId,
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId!,
			LockToken = "tok-1",
			LockedUntil = DateTime.UtcNow.AddMinutes(10),
			Payload = Json(new WorkflowMessage { Event = scheduled, Instance = instance }),
		};
	}

	private static WorkflowEvent ResponseEvent(StepCompletion completion)
		=> ((WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!).Event;

	private static void AssertNoEnvelopeTypeReached(RecordingPayloadSerializer serializer)
		=> Assert.DoesNotContain(
			serializer.Calls,
			call => typeof(WorkflowEvent).IsAssignableFrom(call.Type) || typeof(WorkflowMessage).IsAssignableFrom(call.Type));

	private static void AssertHistoryIsTheEnginesOwnJson(WorkflowStoreCheckpoint checkpoint)
	{
		Assert.NotEmpty(checkpoint.NewHistoryEvents);
		Assert.All(
			checkpoint.NewHistoryEvents,
			envelope => Assert.IsAssignableFrom<WorkflowEvent>(JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))));
	}

	private sealed record EchoInput : BaseInput
	{
		public string Message { get; init; } = string.Empty;
	}

	private sealed record EchoResult : BaseResult
	{
		public string Answer { get; init; } = string.Empty;
	}

	private sealed class EchoWorkflow : WorkflowBase<EchoInput, EchoResult>
	{
		protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
	}

	private sealed class EchoStep : StepBase<EchoInput, EchoResult>
	{
		protected override Task<EchoResult> RunAsync(StepRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
	}

	private sealed class CounterState
	{
		public int Value { get; set; }
	}

	private sealed record AmountInput(int Amount);

	private sealed record CounterReply(int Value);

	private sealed record PayrollInput(int Amount);

	private sealed class CounterEntity : EntityBase<CounterState>
	{
		protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
		{
			AmountInput amount = ReadInput<AmountInput>(input) ?? new AmountInput(0);
			State ??= new CounterState();
			State.Value += amount.Amount;

			return Task.FromResult<object?>(new CounterReply(State.Value));
		}
	}

	private interface IGreetingSteps
	{
		[Step(Name = "Greet", Version = "1")]
		Task<string> GreetAsync(string name, int times);
	}

	private sealed class Greeter : IGreetingSteps
	{
		public Task<string> GreetAsync(string name, int times)
			=> Task.FromResult(string.Join(' ', Enumerable.Repeat($"hi {name}", times)));
	}
}
