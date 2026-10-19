// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

namespace GoldBull.Workflow;

/// <summary>Proves what <c>HashAsync</c> hashes, and that the value it returned once is the value it keeps returning.</summary>
public sealed class HashAsyncTests
{
	// Computed independently of the engine from the documented fields, each behind its length: the label, the instance
	// id, the execution id, the task id, the turn's time in ticks, the call name and the digest of the canonical input.
	private const string GOLDEN_WITH_INPUT = "f75be5b7dbbc18ca2950b2733d6aa8b417fd6a2dfd02fd797323b855477fa513";
	private const string GOLDEN_WITHOUT_INPUT = "ab636dcb4e965327d9987559414d48ffb8fc88cf724a3dc3e8e08eedb043d167";

	private static readonly DateTime _turnTime = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_WithAnInput_ReturnsTheGoldenValue()
		=> Assert.Equal(GOLDEN_WITH_INPUT, Hash(context => context.HashAsync("fingerprint", new { Sku = "a-1", OrderId = 7 })));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_WithoutAnInput_ReturnsTheGoldenValue_AndSoDoesANullInput()
	{
		Assert.Equal(GOLDEN_WITHOUT_INPUT, Hash(context => context.HashAsync("fingerprint")));
		Assert.Equal(GOLDEN_WITHOUT_INPUT, Hash(context => context.HashAsync("fingerprint", (object?)null)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_TwoCallsAlike_ReturnDifferentValues()
	{
		string both = Hash(async context => await context.HashAsync("n").ConfigureAwait(true) + "|" + await context.HashAsync("n").ConfigureAwait(true));

		string[] values = both.Split('|');
		Assert.Equal(64, values[0].Length);
		Assert.NotEqual(values[0], values[1]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_TheNameAndTheInput_ChangeTheValue()
	{
		Assert.NotEqual(Hash(context => context.HashAsync("a")), Hash(context => context.HashAsync("A")));
		Assert.NotEqual(Hash(context => context.HashAsync("n", 1)), Hash(context => context.HashAsync("n", 2)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_TwoTuples_ChangeTheValue()
		=> Assert.NotEqual(Hash(context => context.HashAsync("n", (1, "a"))), Hash(context => context.HashAsync("n", (2, "a"))));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_ASequenceThatCanBeReadOnce_ReturnsTheValueOfItsList()
	{
		string list = Hash(context => context.HashAsync("n", new { Items = (IEnumerable<int>)new List<int> { 1, 2 } }));

		Assert.Equal(list, Hash(context => context.HashAsync("n", new { Items = Once(1, 2) })));
		Assert.NotEqual(list, Hash(context => context.HashAsync("n", new { Items = Once(3) })));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_ADerivedRecordWithASealedRecordList_IsAcceptedAndKeepsEveryMember()
	{
		string first = Hash(context => context.HashAsync("n", new OrderLikeInput { OrderId = "o-1", Lines = [new("book", 1)] }));

		Assert.Equal(64, first.Length);
		Assert.NotEqual(first, Hash(context => context.HashAsync("n", new OrderLikeInput { OrderId = "o-1", Lines = [new("book", 2)] })));
		Assert.NotEqual(first, Hash(context => context.HashAsync("n", new OrderLikeInput { OrderId = "o-2", Lines = [new("book", 1)] })));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_ACancellationToken_IsNotHashed()
	{
		using CancellationTokenSource source = new();

		Assert.Equal(GOLDEN_WITHOUT_INPUT, Hash(context => context.HashAsync("fingerprint", source.Token)));
		Assert.Equal(GOLDEN_WITH_INPUT, Hash(context => context.HashAsync("fingerprint", new { OrderId = 7, Sku = "a-1" }, source.Token)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_ACanceledToken_ThrowsAndTakesNoTaskId()
	{
		string value = Hash(async context =>
		{
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.HashAsync("fingerprint", new CancellationToken(canceled: true))).ConfigureAwait(true);
			return await context.HashAsync("fingerprint").ConfigureAwait(true);
		});

		Assert.Equal(GOLDEN_WITHOUT_INPUT, value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_TheHostsPayloadSerializer_HasNoPartInTheValue()
		=> Assert.Equal(
			GOLDEN_WITH_INPUT,
			Hash(context => context.HashAsync("fingerprint", new { OrderId = 7, Sku = "a-1" }), new ThrowingPayloadSerializer()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_TheCulture_HasNoPartInTheValue()
	{
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			Assert.Equal(GOLDEN_WITH_INPUT, Hash(context => context.HashAsync("fingerprint", new { OrderId = 7, Sku = "a-1" })));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HashAsync_AReplay_ReturnsTheStoredValue()
	{
		WorkflowReplayState state = State(new GlobalStepResult { TaskId = 0, Step = WorkflowGlobalSteps.HASH, Name = "fingerprint", Result = "altered" });

		Assert.Equal("altered", Run(state, context => context.HashAsync("fingerprint", new { OrderId = 8 })));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HashAsync_TheInput_IsNowhereInHistory()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.HashAsync("n", new { Account = "marker-4711" }).ConfigureAwait(true));

		WorkflowCheckpointRequest turn = await harness.StartAsync(definition);

		Assert.Single(GlobalStepHarness.ResultsOf(turn));
		Assert.All(turn.ReplayState.Events, recorded => Assert.DoesNotContain("marker-4711", JsonPayloadSerializer.Default.Serialize(recorded)!, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("number")]
	[InlineData("duplicate name")]
	[InlineData("unpaired surrogate in a value")]
	[InlineData("unpaired surrogate in a name")]
	[InlineData("colliding names")]
	[InlineData("throwing getter")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HashAsync_ARefusedInput_IsNowhereInTheStoredFailureOrTheLog(string kind)
	{
		// Every refusal is read from the history, the failure detail, the messages the turn queues and the log.
		(object Input, string[] Markers, string Kind) refused = kind switch
		{
			"number" => (JsonSerializer.Deserialize<JsonElement>("""{"marker-name-4711":9007199254740993}"""), ["marker-name-4711", "9007199254740993"], "cannot be held exactly"),
			"duplicate name" => (JsonSerializer.Deserialize<JsonElement>("""{"marker-name-4711":1,"marker-name-4711":2}"""), ["marker-name-4711"], "twice"),
			"unpaired surrogate in a value" => (new Dictionary<string, string>(StringComparer.Ordinal) { ["marker-name-4711"] = "marker-value-4711\ud800" }, ["marker-name-4711", "marker-value-4711"], "unpaired surrogate"),
			"colliding names" => (new Colliding(), ["MarkerName4711", nameof(Colliding)], "cannot be written as JSON"),
			"throwing getter" => (new Failing(), ["marker-value-4711"], "cannot be written as JSON"),
			_ => (new Dictionary<string, int>(StringComparer.Ordinal) { ["marker-name-4711\ud800"] = 1 }, ["marker-name-4711"], "unpaired surrogate"),
		};
		MessageLogger logger = new();

		WorkflowCheckpointRequest turn = await Dispatch(new ScriptedWorkflowDefinition(async (context, _) => await context.HashAsync("n", refused.Input).ConfigureAwait(true)), logger);

		ExecutionCompletedRecord completion = GlobalStepHarness.CompletionOf(turn);
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.NotNull(completion.FailureDetails);
		Assert.Contains(refused.Kind, JsonPayloadSerializer.Default.Serialize(completion)!, StringComparison.Ordinal);

		List<string> stored =
		[
			.. turn.ReplayState.Events.Select(static recorded => JsonPayloadSerializer.Default.Serialize(recorded)!),
			.. GlobalStepHarness.HistoryOf(turn).Select(static recorded => JsonPayloadSerializer.Default.Serialize(recorded)!),
			.. turn.StepMessages.Concat(turn.TimerMessages).Concat(turn.WorkflowMessages).Select(static message => JsonPayloadSerializer.Default.Serialize(message.Event)!),
			turn.CustomStatus ?? string.Empty,
			.. logger.Entries,
		];
		Assert.NotEmpty(logger.Entries);
		foreach (string marker in refused.Markers)
		{
			Assert.All(stored, entry => Assert.DoesNotContain(marker, entry, StringComparison.OrdinalIgnoreCase));
		}
	}

	private static IEnumerable<int> Once(params int[] items)
	{
		return Drain(new Queue<int>(items));

		static IEnumerable<int> Drain(Queue<int> queue)
		{
			while (queue.TryDequeue(out int item))
			{
				yield return item;
			}
		}
	}

	private static async Task<WorkflowCheckpointRequest> Dispatch(WorkflowDefinition definition, ILogger logger)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "instance-1", ExecutionId = "exec-1" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "instance-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance }],
		};
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		int served = 0;
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			Logger = logger,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}

	private static string Hash(Func<WorkflowRunContext, Task<string>> call, IPayloadSerializer? serializer = null)
		=> Run(State(), call, serializer);

	private static string Run(WorkflowReplayState state, Func<WorkflowRunContext, Task<string>> call, IPayloadSerializer? serializer = null)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) => await call(context).ConfigureAwait(true));

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition, serializer).Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		return completion.Result!;
	}

	private static WorkflowReplayState State(params GlobalStepResult[] results)
		=> new(
		[
			new TurnStartedRecord { EventId = -1, Timestamp = _turnTime, GlobalResults = results.Length == 0 ? null : results },
			new ExecutionStartedRecord { EventId = -1, Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" } },
		]);

	private sealed record OrderLikeInput : BaseInput
	{
		public required string OrderId { get; init; }

		public IReadOnlyList<OrderLikeLine> Lines { get; init; } = [];
	}

	private sealed record OrderLikeLine(string Sku, int Quantity);

	private sealed class Colliding
	{
		public int MarkerName4711 { get; init; }

		[JsonPropertyName("markerName4711")]
		public int Other { get; init; }
	}

	private sealed class Failing
	{
		[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "The getter that fails is what the test is about.")]
		[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "The serializer reads instance members.")]
		public string Value => throw new InvalidOperationException("marker-value-4711");
	}

	private sealed class MessageLogger : ILogger
	{
		private readonly List<string> _entries = [];

		public IReadOnlyList<string> Entries
		{
			get
			{
				lock (_entries)
				{
					return [.. _entries];
				}
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (_entries)
			{
				// The message, the structured state and the whole exception, including its inner exceptions.
				_entries.Add($"{formatter(state, exception)} {state} {exception}");
			}
		}
	}

	private sealed class ThrowingPayloadSerializer : IPayloadSerializer
	{
		public string? Serialize(object? value) => throw new InvalidOperationException("The host's serializer must not be used.");

		public string? Serialize(object? value, bool formatted) => throw new InvalidOperationException("The host's serializer must not be used.");

		public object? Deserialize(string? data, Type type) => throw new InvalidOperationException("The host's serializer must not be used.");
	}
}
