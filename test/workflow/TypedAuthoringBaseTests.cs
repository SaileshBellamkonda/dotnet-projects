// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves the typed authoring layer over the engine's untyped definitions.
/// </summary>
/// <remarks>
/// These two classes are the only place in the authoring surface that knows a payload is JSON, so the boundary
/// they draw is what is worth testing: a typed value goes in, the engine sees the serialized form it persists,
/// and the round trip comes back intact. Everything else here is plumbing the engine already covers.
/// </remarks>
public sealed class TypedAuthoringBaseTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowBase_DeserializesItsInputAndSerializesItsResult()
	{
		EchoWorkflow workflow = new();
		WorkflowRunContext context = NewContext();

		string? output = await workflow.Execute(context, _serializer.Serialize(new EchoInput { Message = "hello" })).ConfigureAwait(true);

		Assert.Equal("hello", workflow.Seen?.Message);

		// The engine receives the serialized form, not the object — that is what it persists and replays.
		EchoResult result = (EchoResult)_serializer.Deserialize(output, typeof(EchoResult))!;
		Assert.Equal("HELLO", result.Answer);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowBase_ExposesTheContextForTheTurnCurrentlyExecuting()
	{
		// Set per turn rather than held across them: a continue-as-new runs a new generation with its own
		// context, and scheduling against a stale one would target a generation that has ended.
		EchoWorkflow workflow = new();
		WorkflowRunContext first = NewContext("exec-1");
		WorkflowRunContext second = NewContext("exec-2");

		await workflow.Execute(first, _serializer.Serialize(new EchoInput { Message = "a" })).ConfigureAwait(true);
		Assert.Same(first, workflow.ObservedContext);

		await workflow.Execute(second, _serializer.Serialize(new EchoInput { Message = "b" })).ConfigureAwait(true);
		Assert.Same(second, workflow.ObservedContext);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowBase_ForwardsExternalEventsToTheTypedHook()
	{
		EchoWorkflow workflow = new();

		workflow.HandleExternalEvent(NewContext(), "Approved", "\"payload\"");

		Assert.Equal(("Approved", "\"payload\""), workflow.LastEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowBase_SerializesTheCustomStatus_AndReportsNoneByDefault()
	{
		Assert.Null(new SilentWorkflow().GetStatus());

		EchoWorkflow reporting = new() { Status = "halfway" };
		Assert.Equal("\"halfway\"", reporting.GetStatus());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepBase_DeserializesItsInputAndSerializesItsResult()
	{
		EchoStep step = new();
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "i-1" } };

		string? output = await step.Run(context, _serializer.Serialize(new EchoInput { Message = "world" })).ConfigureAwait(true);

		Assert.Equal("world", step.Seen?.Message);
		Assert.Equal("WORLD", ((EchoResult)_serializer.Deserialize(output, typeof(EchoResult))!).Answer);
	}

	// A workflow schedules a step with the array of its arguments, not with the input alone.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepBase_ReadsItsInputFromTheArgumentArray()
	{
		EchoStep step = new();
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "i-1" } };

		await step.Run(context, _serializer.Serialize(new object[] { new EchoInput { Message = "world" } })).ConfigureAwait(true);

		Assert.Equal("world", step.Seen?.Message);
	}

	[Theory]
	[InlineData("[]")]
	[InlineData("""[{"message":"a"},{"message":"b"}]""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepBase_RefusesAnArgumentArrayWithoutExactlyOneArgument(string input)
	{
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "i-1" } };

		await Assert.ThrowsAsync<InvalidOperationException>(() => new EchoStep().Run(context, input)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowBase_UsesTheConstructorSuppliedSerializer_NotTheHardcodedJsonDefault()
	{
		SpyPayloadSerializer spy = new();
		SpiedEchoWorkflow workflow = new(spy);

		await workflow.Execute(NewContext(), spy.Serialize(new EchoInput { Message = "hello" })).ConfigureAwait(true);

		Assert.True(spy.SerializeCalled);
		Assert.True(spy.DeserializeCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StepBase_UsesTheConstructorSuppliedSerializer_NotTheHardcodedJsonDefault()
	{
		SpyPayloadSerializer spy = new();
		SpiedEchoStep step = new(spy);

		await step.Run(new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "i-1" } }, spy.Serialize(new EchoInput { Message = "world" })).ConfigureAwait(true);

		Assert.True(spy.SerializeCalled);
		Assert.True(spy.DeserializeCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Bases_AreTheEnginesOwnDefinitionTypes()
	{
		// The whole point of the layer: the engine dispatches these without knowing they are typed.
		WorkflowDefinition workflow = new EchoWorkflow();
		StepDefinition step = new EchoStep();

		Assert.NotNull(await workflow.Execute(NewContext(), _serializer.Serialize(new EchoInput { Message = "x" })).ConfigureAwait(true));
		Assert.NotNull(await step.Run(new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "i-1" } }, _serializer.Serialize(new EchoInput { Message = "y" })).ConfigureAwait(true));
	}

	private static ReplayWorkflowRunContext NewContext(string executionId = "exec-1")
		=> new ReplayWorkflowRunContext(
			new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = executionId },
			new JsonPayloadSerializer());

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
		public EchoInput? Seen { get; private set; }

		public WorkflowRunContext? ObservedContext { get; private set; }

		public (string Name, string? Input)? LastEvent { get; private set; }

		public string? Status { get; init; }

		protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
		{
			Seen = input;
			ObservedContext = Context;

			return Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
		}

		protected override void OnEvent(string name, string? input) => LastEvent = (name, input);

		protected override object? OnGetStatus() => Status;
	}

	private sealed class SilentWorkflow : WorkflowBase<EchoInput, EchoResult>
	{
		protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult());
	}

	private sealed class EchoStep : StepBase<EchoInput, EchoResult>
	{
		public EchoInput? Seen { get; private set; }

		protected override Task<EchoResult> RunAsync(StepRunContext context, EchoInput input)
		{
			Seen = input;
			return Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
		}
	}

	/// <summary>A workflow whose constructor forwards an explicit serializer, proving the base class no longer hardcodes one.</summary>
	private sealed class SpiedEchoWorkflow(IPayloadSerializer serializer) : WorkflowBase<EchoInput, EchoResult>(serializer)
	{
		protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
	}

	/// <summary>A step whose constructor forwards an explicit serializer, proving the base class no longer hardcodes one.</summary>
	private sealed class SpiedEchoStep(IPayloadSerializer serializer) : StepBase<EchoInput, EchoResult>(serializer)
	{
		protected override Task<EchoResult> RunAsync(StepRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message.ToUpperInvariant() });
	}

	/// <summary>Wraps a real <see cref="JsonPayloadSerializer"/> while recording whether it was actually invoked.</summary>
	private sealed class SpyPayloadSerializer : IPayloadSerializer
	{
		private readonly JsonPayloadSerializer _inner = new();

		public bool SerializeCalled { get; private set; }

		public bool DeserializeCalled { get; private set; }

		public string? Serialize(object? value)
		{
			SerializeCalled = true;
			return _inner.Serialize(value);
		}

		public string? Serialize(object? value, bool formatted)
		{
			SerializeCalled = true;
			return _inner.Serialize(value, formatted);
		}

		public object? Deserialize(string? data, Type type)
		{
			DeserializeCalled = true;
			return _inner.Deserialize(data, type);
		}
	}
}
