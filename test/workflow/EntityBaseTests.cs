// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="EntityBase{TState}"/>, the typed façade over the engine's untyped
/// <see cref="EntityDefinition"/>.
/// </summary>
/// <remarks>
/// <strong>The rollback tests are the ones that matter.</strong> An entity is the durable record, so an operation
/// that throws part-way through must commit nothing — not the mutation it had already made, and not a
/// half-applied version of it. That is stricter than a step, which has no state to unwind, and it is the promise
/// that lets an entity author throw freely instead of hand-rolling compensation.
/// </remarks>
public sealed class EntityBaseTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_FirstOperationOnAnEntityThatDoesNotExist_SeesNullState()
	{
		// The ordinary case, not an error: signalling an entity nobody has addressed before creates it.
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("add", state: null, input: "5")).ConfigureAwait(true);

		Assert.Null(result.FailureDetails);
		Assert.Contains("\"value\":5", result.State, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_MutatesTheDeserializedState_AndCommitsIt()
	{
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("add", state: """{"Value":10}""", input: "5")).ConfigureAwait(true);

		Assert.Contains("\"value\":15", result.State, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_ReturnsAReply_ForACallerThatAwaitedOne()
	{
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("get", state: """{"Value":42}""", input: null)).ConfigureAwait(true);

		Assert.Equal("42", result.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_SettingStateToNull_DeletesTheEntity()
	{
		// No separate delete flag: "has no state" and "does not exist" are the same condition for an entity.
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("delete", state: """{"Value":10}""", input: null)).ConfigureAwait(true);

		Assert.Null(result.State);
		Assert.Null(result.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_OperationThrows_ReportsTheFailureWithoutCommittingAnything()
	{
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("explode", state: """{"Value":10}""", input: null)).ConfigureAwait(true);

		Assert.NotNull(result.FailureDetails);
		Assert.Equal("System.InvalidOperationException", result.FailureDetails.ErrorType);
		Assert.Equal("""{"Value":10}""", result.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_OperationMutatesThenThrows_CommitsTheStateItStartedWith()
	{
		// The one that would ship broken if the original state were captured as an object rather than as its
		// serialized text: the operation mutates in place, so an object "snapshot" would already hold the change.
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("add-then-explode", state: """{"Value":10}""", input: "5")).ConfigureAwait(true);

		Assert.NotNull(result.FailureDetails);
		Assert.Equal("""{"Value":10}""", result.State);
		Assert.DoesNotContain("15", result.State, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_UnknownOperation_IsAFailureRatherThanASilentNoOp()
	{
		// A no-op against a durable value is far harder to diagnose than a failure a caller can see.
		CounterEntity entity = new();

		EntityOperationResult result = await entity.RunOperation(new FakeContext("nonsense", state: """{"Value":10}""", input: null)).ConfigureAwait(true);

		Assert.NotNull(result.FailureDetails);
		Assert.Equal("""{"Value":10}""", result.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunOperation_UsesTheConstructorSuppliedSerializer_NotTheHardcodedJsonDefault()
	{
		SpyPayloadSerializer spy = new();
		SpiedCounterEntity entity = new(spy);

		// A non-null starting state, so EntityBase.Deserialize actually calls the serializer rather than
		// short-circuiting on a null "entity does not exist yet" input.
		await entity.RunOperation(new FakeContext("add", state: """{"Value":10}""", input: "5")).ConfigureAwait(true);

		Assert.True(spy.SerializeCalled);
		Assert.True(spy.DeserializeCalled);
	}

	/// <summary>A counter entity, the canonical durable-entity example.</summary>
	private sealed class CounterEntity : EntityBase<CounterState>
	{
		protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
		{
			switch (operationName)
			{
				case "add":
					State ??= new CounterState();
					State.Value += int.Parse(input!, System.Globalization.CultureInfo.InvariantCulture);
					return Task.FromResult<object?>(null);

				case "get":
					return Task.FromResult<object?>(State?.Value ?? 0);

				case "delete":
					State = null;
					return Task.FromResult<object?>(null);

				case "add-then-explode":
					State!.Value += int.Parse(input!, System.Globalization.CultureInfo.InvariantCulture);
					throw new InvalidOperationException("after mutating");

				case "explode":
					throw new InvalidOperationException("before mutating");

				default:
					throw new InvalidOperationException($"Unknown operation '{operationName}'.");
			}
		}
	}

	private sealed class CounterState
	{
		public int Value { get; set; }
	}

	/// <summary>A counter entity whose constructor forwards an explicit serializer, proving the base class no longer hardcodes one.</summary>
	private sealed class SpiedCounterEntity(IPayloadSerializer serializer) : EntityBase<CounterState>(serializer)
	{
		protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
		{
			State ??= new CounterState();
			State.Value += int.Parse(input!, System.Globalization.CultureInfo.InvariantCulture);
			return Task.FromResult<object?>(null);
		}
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

	/// <summary>The narrowest context an operation can be run against: it answers questions and records requests.</summary>
	private sealed class FakeContext(string operationName, string? state, string? input) : EntityOperationContext
	{
		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "@counter@abc", ExecutionId = "e-1" };

		public override string EntityName => "counter";

		public override string EntityKey => "abc";

		public override string OperationName { get; } = operationName;

		public override string? Input { get; } = input;

		public override string? State { get; } = state;

		public override void SignalEntity(string instanceId, string operationName, object? input, DateTime? deliverAt = null)
		{
		}

		public override void StartWorkflow(string name, string? version, string? instanceId, object? input)
		{
		}
	}
}
