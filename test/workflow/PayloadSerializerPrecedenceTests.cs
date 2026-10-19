// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves which <see cref="IPayloadSerializer"/> the authoring base classes pick: the one passed to their constructor,
/// else the run context's, else <see cref="JsonPayloadSerializer.Default"/>.
/// </summary>
/// <remarks>
/// The order matters because the engine's configured serializer reaches authored code only through the run context.
/// A constructor argument has to keep winning, so a workflow that deliberately pins a format is not silently moved by a
/// host-wide registration; and the default has to hold when no context supplies one, so a context double written
/// before the property existed keeps working.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PayloadSerializerPrecedenceTests
{
	[Fact]
	public async Task WorkflowBase_ConstructorArgumentBeatsTheRunContextsSerializer()
	{
		RecordingPayloadSerializer fromConstructor = new();
		RecordingPayloadSerializer fromContext = new();
		EchoWorkflow workflow = new(fromConstructor);

		await workflow.Execute(NewReplayContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Equal(1, fromConstructor.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, fromConstructor.SerializeCount(typeof(EchoResult)));
		Assert.Empty(fromContext.Calls);
	}

	[Fact]
	public async Task WorkflowBase_WithoutAConstructorArgument_UsesTheRunContextsSerializer()
	{
		RecordingPayloadSerializer fromContext = new();
		EchoWorkflow workflow = new();

		await workflow.Execute(NewReplayContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Equal(1, fromContext.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, fromContext.SerializeCount(typeof(EchoResult)));
	}

	[Fact]
	public async Task WorkflowBase_WithNeitherAConstructorArgumentNorAContextOverride_UsesTheJsonDefault()
	{
		BareRunContext context = new();
		EchoWorkflow workflow = new();

		string? output = await workflow.Execute(context, Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Same(JsonPayloadSerializer.Default, context.PayloadSerializer);
		Assert.Equal(Json(new EchoResult { Answer = "a" }), output);
	}

	[Fact]
	public void WorkflowBase_GetStatus_BeforeAnyTurn_FallsBackToTheJsonDefault()
	{
		// No turn has run, so there is no context to ask: the status must still serialize, with the default.
		EchoWorkflow workflow = new() { Status = "halfway" };

		Assert.Equal("\"halfway\"", workflow.GetStatus());
	}

	[Fact]
	public async Task WorkflowBase_GetStatus_AfterATurn_UsesThatTurnsContextSerializer()
	{
		RecordingPayloadSerializer fromContext = new();
		EchoWorkflow workflow = new() { Status = "halfway" };
		await workflow.Execute(NewReplayContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);
		int before = fromContext.SerializeCount(typeof(string));

		string? status = workflow.GetStatus();

		Assert.Equal("\"halfway\"", status);
		Assert.Equal(before + 1, fromContext.SerializeCount(typeof(string)));
	}

	[Fact]
	public async Task WorkflowBase_GetStatus_ConstructorArgumentStillWins()
	{
		RecordingPayloadSerializer fromConstructor = new();
		RecordingPayloadSerializer fromContext = new();
		EchoWorkflow workflow = new(fromConstructor) { Status = "halfway" };
		await workflow.Execute(NewReplayContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		_ = workflow.GetStatus();

		Assert.Equal(1, fromConstructor.SerializeCount(typeof(string)));
		Assert.Empty(fromContext.Calls);
	}

	[Fact]
	public async Task StepBase_ConstructorArgumentBeatsTheStepContextsSerializer()
	{
		RecordingPayloadSerializer fromConstructor = new();
		RecordingPayloadSerializer fromContext = new();
		EchoStep step = new(fromConstructor);

		await step.Run(NewStepContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Equal(1, fromConstructor.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, fromConstructor.SerializeCount(typeof(EchoResult)));
		Assert.Empty(fromContext.Calls);
	}

	[Fact]
	public async Task StepBase_WithoutAConstructorArgument_UsesTheStepContextsSerializer()
	{
		RecordingPayloadSerializer fromContext = new();
		EchoStep step = new();

		await step.Run(NewStepContext(fromContext), Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Equal(1, fromContext.DeserializeCount(typeof(EchoInput)));
		Assert.Equal(1, fromContext.SerializeCount(typeof(EchoResult)));
	}

	[Fact]
	public async Task StepBase_WithNeitherAConstructorArgumentNorAContextSerializer_UsesTheJsonDefault()
	{
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "i-1" } };
		EchoStep step = new();

		string? output = await step.Run(context, Json(new EchoInput { Message = "a" })).ConfigureAwait(true);

		Assert.Same(JsonPayloadSerializer.Default, context.PayloadSerializer);
		Assert.Equal(Json(new EchoResult { Answer = "a" }), output);
	}

	[Fact]
	public async Task EntityBase_ConstructorArgumentBeatsTheOperationContextsSerializer()
	{
		RecordingPayloadSerializer fromConstructor = new();
		RecordingPayloadSerializer fromContext = new();
		CounterEntity entity = new(fromConstructor);

		await entity.RunOperation(new OperationContext("add", """{"Value":10}""", """{"Amount":5}""", fromContext)).ConfigureAwait(true);

		Assert.Equal(1, fromConstructor.DeserializeCount(typeof(CounterState)));
		Assert.Equal(1, fromConstructor.DeserializeCount(typeof(AmountInput)));
		Assert.Equal(1, fromConstructor.SerializeCount(typeof(CounterState)));
		Assert.Empty(fromContext.Calls);
	}

	[Fact]
	public async Task EntityBase_WithoutAConstructorArgument_UsesTheOperationContextsSerializer()
	{
		RecordingPayloadSerializer fromContext = new();
		CounterEntity entity = new();

		await entity.RunOperation(new OperationContext("add", """{"Value":10}""", """{"Amount":5}""", fromContext)).ConfigureAwait(true);

		Assert.Equal(1, fromContext.DeserializeCount(typeof(CounterState)));
		Assert.Equal(1, fromContext.DeserializeCount(typeof(AmountInput)));
		Assert.Equal(1, fromContext.SerializeCount(typeof(CounterState)));
	}

	[Fact]
	public async Task EntityBase_WithNeitherAConstructorArgumentNorAContextOverride_UsesTheJsonDefault()
	{
		OperationContext context = new("add", """{"Value":10}""", """{"Amount":5}""", serializer: null);
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(context).ConfigureAwait(true);

		Assert.Same(JsonPayloadSerializer.Default, context.PayloadSerializer);
		Assert.Equal(Json(new CounterState { Value = 15 }), result.State);
	}

	private static ReplayWorkflowRunContext NewReplayContext(IPayloadSerializer serializer)
		=> new(new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" }, serializer);

	private static StepRunContext NewStepContext(IPayloadSerializer serializer)
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "inst-1" }, PayloadSerializer = serializer };

	private static string Json(object value) => JsonPayloadSerializer.Default.Serialize(value)!;

	private sealed record EchoInput : BaseInput
	{
		public string Message { get; init; } = string.Empty;
	}

	private sealed record EchoResult : BaseResult
	{
		public string Answer { get; init; } = string.Empty;
	}

	private sealed class EchoWorkflow(IPayloadSerializer? serializer = null) : WorkflowBase<EchoInput, EchoResult>(serializer)
	{
		public string? Status { get; init; }

		protected override Task<EchoResult> ExecuteAsync(WorkflowRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message });

		protected override object? OnGetStatus() => Status;
	}

	private sealed class EchoStep(IPayloadSerializer? serializer = null) : StepBase<EchoInput, EchoResult>(serializer)
	{
		protected override Task<EchoResult> RunAsync(StepRunContext context, EchoInput input)
			=> Task.FromResult(new EchoResult { Answer = input.Message });
	}

	private sealed class CounterState
	{
		public int Value { get; set; }
	}

	private sealed record AmountInput(int Amount);

	private sealed class CounterEntity(IPayloadSerializer? serializer = null) : EntityBase<CounterState>(serializer)
	{
		protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
		{
			AmountInput amount = ReadInput<AmountInput>(input) ?? new AmountInput(0);
			State ??= new CounterState();
			State.Value += amount.Amount;

			return Task.FromResult<object?>(null);
		}
	}

	/// <summary>A workflow context written the way every pre-existing test double is: it does not override <c>PayloadSerializer</c>.</summary>
	private sealed class BareRunContext : WorkflowRunContext
	{
		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => DateTime.UnixEpoch;

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => throw new NotSupportedException();
	}

	/// <summary>The narrowest entity context: it answers questions, optionally overrides the serializer, and records nothing.</summary>
	private sealed class OperationContext(string operationName, string? state, string? input, IPayloadSerializer? serializer) : EntityOperationContext
	{
		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "@counter@abc", ExecutionId = "e-1" };

		public override string EntityName => "counter";

		public override string EntityKey => "abc";

		public override string OperationName { get; } = operationName;

		public override string? Input { get; } = input;

		public override string? State { get; } = state;

		public override IPayloadSerializer PayloadSerializer => serializer ?? base.PayloadSerializer;

		public override void SignalEntity(string instanceId, string operationName, object? input, DateTime? deliverAt = null)
		{
		}

		public override void StartWorkflow(string name, string? version, string? instanceId, object? input)
		{
		}
	}
}
