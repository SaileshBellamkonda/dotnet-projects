// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Measures whether the schema's write routines deadlock, or fail in any other way, when many of them run at once over the
/// same few instance ids: batched sends in opposite orders, creates, a create that replaces a finished instance while that
/// instance's step completes, and checkpoints that start children, signal entities and message each other.
/// </summary>
/// <remarks>
/// <para>
/// <strong>A measurement, not a proof.</strong> Every call goes through the store's public API into the real procedures, in
/// a container, one round after another; a round starts all its calls from one gate so they overlap. The test fails on the
/// first deadlock (SQLSTATE <c>40P01</c>) or on any store exception that the shape it came from is not meant to raise, and
/// prints the counts per shape and the server's own account of the first deadlock. A pass says that none occurred in the
/// rounds that ran, no more.
/// </para>
/// <para>
/// <strong>What it looks for.</strong> Routines that lock several rows must all lock them in one order, or two of them wait for
/// each other. Each of the orders below was found in the server's own account of a deadlock.
/// <list type="bullet">
/// <item>A replacing create takes the instance row and then deletes the instance's step messages, so a step completion
/// has to take the instance row before the step row: taking the step row first, it waits for the create, which waits for it.</item>
/// <item>A checkpoint takes its own instance row and the rows of the other instances it messages, and so does the visibility
/// update of a batched send. Two such calls over the same ids in opposite orders, or two claimed instances messaging each
/// other, wait for each other unless every one of them takes the rows in one order, its own row included.</item>
/// <item>The checkpoint's bootstrap and the send's bootstrap insert the children they start. An insert that finds the id
/// being inserted by another transaction waits for it, so two calls starting the same children must insert them in the same
/// order, and take the other rows they need in that order too.</item>
/// </list>
/// </para>
/// <para>
/// <strong>Late keys.</strong> A send or a checkpoint that takes its row locks in order, and then finds an instance that
/// was created while it waited and that another transaction holds, cannot wait for it without leaving the order. That attempt
/// fails with SQLSTATE <c>40001</c> and a message that begins <c>late key</c>, and the procedure repeats itself inside: it
/// discards the attempt, which releases every lock the attempt took, and starts again holding nothing, at most five attempts
/// in all. Only a call whose fifth attempt meets a late key as well ends with that error, applying nothing, which the store
/// reports as a transient failure and the caller repeats. The test counts such an abort apart from deadlocks and from
/// unexpected exceptions (a <c>40001</c> with any other message stays unexpected), prints it beside the deadlock counts, and
/// bounds it per test: the ceiling says how many calls the test accepts that survive five repeats, and a run in which many
/// calls end that way has not fixed the order, only moved the cost.
/// </para>
/// <para>
/// <strong>Timing.</strong> The report prints the time of the rounds per call, so that a change that turns deadlocks into long
/// waits does not pass unnoticed; it asserts nothing about time. Two further tests print timings and assert nothing, for
/// comparing two versions of the schema in one window: how long a single send to many existing targets takes (fan-out), and
/// how the calls of many callers fare when they all address one hot instance (fan-in), which is where a routine that holds
/// the rows it needs for longer would show. The fan-in test has two variants, one in which every call is a send and one in
/// which every call is a checkpoint, and each prints, beside the latencies, what the backends inside a call were waiting for,
/// sampled every few milliseconds from a connection of its own during the timed repeats.
/// </para>
/// <para>
/// <strong>What makes a clean result mean something.</strong> The plan is fixed, not random: the orders are
/// ascending, descending and rotated, the start offsets follow the round number, and the ids and counts are constants, so a
/// run offers the server the same calls every time. What the server's scheduler does with them is not fixed, which is why a
/// pass is reported with the evidence that the calls overlapped (the most calls in flight at once, and how many replace and
/// step completion pairs ran at the same time). All setup runs before the first round, in one hub, so no claim in setup can
/// take an instance that belongs to a round. A hard timeout ends a stalled run, which is reported as a possible hang.
/// </para>
/// <para>
/// The data source of this class lowers <c>deadlock_timeout</c> for its own sessions, so that a deadlock is found in tens of
/// milliseconds instead of a second; the value in effect is printed. A role that may not set it keeps the server's value.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlConcurrencyStressTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string WORKFLOW_NAME = "StressWorkflow";
	private const string ENTITY_NAME = "StressEntity";
	private const string VERSION = "1.0";
	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";
	private const string EVENT_PAYLOAD = """{"eventType":"EventRaised"}""";
	private const string STEP_SCHEDULED_PAYLOAD = """{"eventType":"StepScheduled"}""";
	private const string STEP_COMPLETED_PAYLOAD = """{"eventType":"StepCompleted"}""";
	private const string HISTORY_PAYLOAD = """{"eventType":"TaskScheduled"}""";

	private const string DEADLOCK_SQL_STATE = "40P01";
	private const string RAISED_EXCEPTION_SQL_STATE = "P0001";
	private const string STEP_MISSING_MESSAGE_PREFIX = "No step message";
	private const string LOWERED_DEADLOCK_TIMEOUT_OPTION = "-c deadlock_timeout=50ms";
	private const string INSUFFICIENT_PRIVILEGE_SQL_STATE = "42501";
	private const string LATE_KEY_SQL_STATE = "40001";
	private const string LATE_KEY_MESSAGE_PREFIX = "late key";

	private const int FRESH_ID_COUNT = 3;
	private const int CHILD_ID_COUNT = 6;
	private const int ENTITY_ID_COUNT = 4;
	private const int BOOTSTRAP_PARENT_COUNT = 2;
	private const int MUTUAL_PARENT_COUNT = 3;
	private const int HISTORY_EVENTS_PER_TERMINAL_INSTANCE = 300;
	private const int MAX_POOL_SIZE = 48;
	private const int WARM_CONNECTIONS = 24;
	private const int CLAIM_TIMEOUT_SECONDS = 10;
	private const int HARD_TIMEOUT_SECONDS = 90;

	/// <summary>The rounds of the test that runs every shape together: about twenty calls over two dozen ids per round.</summary>
	private const int MIXED_ROUNDS = 16;

	/// <summary>The rounds of a test that isolates one pair of shapes: as many as the full run, over fewer calls each.</summary>
	private const int FOCUSED_ROUNDS = 16;

	/// <summary>
	/// What each test allows of calls that end in a late-key abort, which a call does only when each of its five attempts met a
	/// late key: a tenth of the deadlocks the same test counted on schema 2.16.0, before the routines took their row locks in one
	/// order (30, 45, 11, 3 and 100).
	/// </summary>
	private const int LATE_KEY_CEILING_REPLACE = 3;
	private const int LATE_KEY_CEILING_MUTUAL = 4;
	private const int LATE_KEY_CEILING_BATCHED = 1;
	private const int LATE_KEY_CEILING_BOOTSTRAPS = 0;
	private const int LATE_KEY_CEILING_ALL_SHAPES = 10;

	private const int FAN_OUT_WARM_UP_SENDS = 2;
	private const int FAN_OUT_TIMED_SENDS = 7;
	private const int FAN_OUT_PLAIN_TARGETS = 500;
	private const int FAN_OUT_ENTITY_TARGETS = 20;
	private const int FAN_OUT_MIXED_PLAIN_TARGETS = 100;

	private const int FAN_IN_CALLERS = 16;
	private const int FAN_IN_CALLS_PER_CALLER = 20;
	private const int FAN_IN_CHECKPOINT_EVERY = 4;
	private const int FAN_IN_OTHER_TARGETS = 8;
	private const int FAN_IN_WARM_UP_REPEATS = 1;
	private const int FAN_IN_TIMED_REPEATS = 3;
	private const int FAN_IN_HARD_TIMEOUT_SECONDS = 180;
	private const int FAN_IN_CHECKPOINTS_ONLY_CALLS_PER_CALLER = 5;
	private const int FAN_IN_SAMPLE_INTERVAL_MILLISECONDS = 5;
	private const int FAN_IN_SAMPLE_CAP = 100_000;
	private const int FAN_IN_SAMPLER_TIMEOUT_SECONDS = 10;
	private const int FAN_IN_SAMPLER_BACKOFF_MILLISECONDS = 200;
	private const int FAN_IN_WAIT_LINES = 8;

	private const Shape ALL_SHAPES = Shape.BatchedSends | Shape.BootstrapSends | Shape.Creates | Shape.Replaces
		| Shape.StepCompletions | Shape.BootstrapCheckpoints | Shape.MutualCheckpoints | Shape.EventCheckpoints;

	private NpgsqlDataSource? _dataSource;
	private PostgreSqlWorkflowStore? _store;
	private string _deadlockTimeout = "unknown";

	/// <summary>The kinds of concurrent call a round can hold. A report counts per shape.</summary>
	[Flags]
	private enum Shape
	{
		None = 0,

		/// <summary>Three <c>SendMessagesAsync</c> batches over every target id, ascending, descending and rotated.</summary>
		BatchedSends = 1,

		/// <summary><c>SendMessagesAsync</c> starting children and entities through a target bootstrap.</summary>
		BootstrapSends = 2,

		/// <summary><c>CreateWorkflowAsync</c> of ids that have no instance, one call per id.</summary>
		Creates = 4,

		/// <summary><c>CreateWorkflowAsync</c> replacing a finished instance.</summary>
		Replaces = 8,

		/// <summary><c>CompleteStepAsync</c> of the step a finished instance left outstanding.</summary>
		StepCompletions = 16,

		/// <summary>Checkpoints starting the same children and entities in opposite orders.</summary>
		BootstrapCheckpoints = 32,

		/// <summary>Claimed instances whose checkpoints each message the others.</summary>
		MutualCheckpoints = 64,

		/// <summary>A checkpoint messaging existing and missing instances in descending order.</summary>
		EventCheckpoints = 128,
	}

	/// <summary>Which failure a call is allowed to end with, because the race it takes part in can legitimately produce it.</summary>
	private enum Allowed
	{
		/// <summary>None: any exception is unexpected.</summary>
		Nothing,

		/// <summary>The id already has an instance, because a bootstrap created it first.</summary>
		InstanceExists,

		/// <summary>The step is gone, because the create that replaced its instance deleted it first.</summary>
		StepMissing,
	}

	/// <summary>Proves, through the schema's own fencing, that the store's replace, send, create and checkpoint routines do not deadlock with each other: every shape at once.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AllShapesTogether_OverTheSameFewIds_RaiseNoDeadlockAndNoUnexpectedError()
	{
		StressReport report = await RunAsync("all shapes together", ALL_SHAPES, MIXED_ROUNDS, terminalCount: 2, LATE_KEY_CEILING_ALL_SHAPES, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertClean(report);
	}

	/// <summary>Measures a create that replaces a finished instance against the completion of the step that instance left outstanding, with batched sends to the same ids.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReplacingAFinishedInstance_WhileItsStepCompletes_RaisesNoDeadlock()
	{
		StressReport report = await RunAsync("replace against step completion", Shape.Replaces | Shape.StepCompletions | Shape.BatchedSends, FOCUSED_ROUNDS, terminalCount: 4, LATE_KEY_CEILING_REPLACE, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertClean(report);
	}

	/// <summary>Measures checkpoints that start the same children and entities in opposite orders, with a send and creates over the same ids.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoints_StartingTheSameChildrenInOppositeOrders_RaiseNoDeadlock()
	{
		StressReport report = await RunAsync("checkpoint bootstraps in opposite orders", Shape.BootstrapCheckpoints | Shape.BootstrapSends | Shape.Creates, FOCUSED_ROUNDS, terminalCount: 0, LATE_KEY_CEILING_BOOTSTRAPS, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertClean(report);
	}

	/// <summary>Measures claimed instances whose checkpoints message each other, with batched sends to the same instances in opposite orders.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoints_MessagingEachOther_RaiseNoDeadlock()
	{
		StressReport report = await RunAsync("checkpoints messaging each other", Shape.MutualCheckpoints | Shape.BatchedSends, FOCUSED_ROUNDS, terminalCount: 0, LATE_KEY_CEILING_MUTUAL, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertClean(report);
	}

	/// <summary>Measures batched sends in opposite orders over existing, missing and entity ids against a checkpoint's messages and against creates.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task BatchedSends_InOppositeOrders_AgainstACheckpointAndCreates_RaiseNoDeadlock()
	{
		StressReport report = await RunAsync("batched sends in opposite orders", Shape.BatchedSends | Shape.BootstrapSends | Shape.EventCheckpoints | Shape.Creates, FOCUSED_ROUNDS, terminalCount: 0, LATE_KEY_CEILING_BATCHED, TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertClean(report);
	}

	/// <summary>
	/// Prints, and asserts nothing, how long one <c>SendMessagesAsync</c> to many distinct existing targets takes: to 1, 10, 100 and
	/// 500 plain targets, and separately to 100 plain and 20 entity targets, each the median of several sends after a warm-up, so
	/// that two versions of the schema can be compared in one window.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanOut_OneSendToManyExistingTargets_PrintsTheElapsedTime()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string[] plainIds = [.. Enumerable.Range(0, FAN_OUT_PLAIN_TARGETS).Select(index => $"fan-out-{index:D4}")];
		string[] entityIds = [.. Enumerable.Range(0, FAN_OUT_ENTITY_TARGETS).Select(index => EntityInstanceId.Format(ENTITY_NAME, $"fan-out-{index:D2}"))];

		foreach (string instanceId in plainIds.Concat(entityIds))
		{
			await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(true);
		}

		StringBuilder text = new();
		text.AppendLine(CultureInfo.InvariantCulture, $"Fan-out timing: one SendMessagesAsync to distinct existing targets, median of {FAN_OUT_TIMED_SENDS} after {FAN_OUT_WARM_UP_SENDS} warm-up sends (milliseconds, not asserted).");
		foreach (int count in new[] { 1, 10, 100, FAN_OUT_PLAIN_TARGETS })
		{
			IReadOnlyList<WorkflowOutboundMessage> batch = [.. plainIds.Take(count).Select(PlainEvent)];
			double median = await MedianSendMillisecondsAsync(batch, cancellationToken).ConfigureAwait(true);
			text.AppendLine(CultureInfo.InvariantCulture, $"  {count,4} plain targets: {median,8:0.0} ms");
		}

		IReadOnlyList<WorkflowOutboundMessage> mixed = [.. plainIds.Take(FAN_OUT_MIXED_PLAIN_TARGETS).Select(PlainEvent), .. entityIds.Select(EntitySignal)];
		double mixedMedian = await MedianSendMillisecondsAsync(mixed, cancellationToken).ConfigureAwait(true);
		text.AppendLine(CultureInfo.InvariantCulture, $"  {FAN_OUT_MIXED_PLAIN_TARGETS,4} plain and {FAN_OUT_ENTITY_TARGETS} entity targets: {mixedMedian,8:0.0} ms");

		Note(text.ToString());
	}

	/// <summary>
	/// Prints, and asserts nothing, how calls fare when many callers address one hot instance: sixteen callers make twenty calls each,
	/// all addressing one existing plain instance. Three calls in four are a batched send to it and to one to three other existing
	/// instances; one in four is a checkpoint of another claimed instance that messages it, half of those claimed instances sorting
	/// before the hot one and half after it. Every call is timed, a failed one too. The line printed is the median over three timed
	/// repeats, after a warm-up, of the 50th and 95th percentile and the maximum of the calls' latencies and of the time all the
	/// calls took, with the deadlocks, late-key aborts and other failures counted and not judged (the stress tests assert those),
	/// so that two versions of the schema can be compared in one window. A second line gives the statistics by kind of call, and a
	/// block after it says what the backends inside a call were waiting for (see <see cref="WaitSampler"/>).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		string description = string.Create(CultureInfo.InvariantCulture, $"one in {FAN_IN_CHECKPOINT_EVERY} a checkpoint messaging the hot instance, the rest batched sends to it and 1 to 3 others");
		FanInPlan plan = new("Fan-in timing", FAN_IN_CALLS_PER_CALLER, FAN_IN_CHECKPOINT_EVERY, description, ReportsKinds: true);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// The same measurement with no checkpoint: every one of the twenty calls of every caller is a batched send to the hot instance
	/// and to one to three others. It prints the same line and the same block of waits, so that what the sends cost on their own
	/// can be told from what the checkpoints add.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_SendsOnly_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		FanInPlan plan = new("Fan-in sends only", FAN_IN_CALLS_PER_CALLER, CheckpointEvery: 0, "every call a batched send to the hot instance and 1 to 3 others", ReportsKinds: false);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// The same measurement with no send: every one of the five calls of every caller is a checkpoint of another claimed instance
	/// that messages the hot instance, so that a repeat uses as many claims (eighty) as the mixed measurement does. It prints the
	/// same line and the same block of waits.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_CheckpointsOnly_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		FanInPlan plan = new("Fan-in checkpoints only", FAN_IN_CHECKPOINTS_ONLY_CALLS_PER_CALLER, CheckpointEvery: 1, "every call a checkpoint of another claimed instance that messages the hot instance", ReportsKinds: false);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// Runs one variant of the fan-in measurement under its own hard timeout and prints what it found. The warm-up repeat is not
	/// sampled; the timed ones are, by a connection of the sampler's own that is opened before the first repeat.
	/// </summary>
	private async Task RunFanInAsync(FanInPlan plan)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(FAN_IN_HARD_TIMEOUT_SECONDS));
		CancellationToken cancellationToken = timeout.Token;

		int repeats = FAN_IN_WARM_UP_REPEATS + FAN_IN_TIMED_REPEATS;
		int checkpointsPerRepeat = FAN_IN_CALLERS * plan.CheckpointsPerCaller;
		List<FanInRepeat> timed = [];
		WaitSampler sampler = new(fixture.ConnectionString);
		await using (sampler.ConfigureAwait(true))
		{
			bool timedOut = false;
			try
			{
				await sampler.OpenAsync(cancellationToken).ConfigureAwait(true);
				await WarmPoolAsync(cancellationToken).ConfigureAwait(true);

				// All claims first: a claim takes whichever instance is claimable, so the hot instance and the others are made afterwards.
				// A claim is spent by its checkpoint, so every checkpoint of every repeat has one of its own.
				List<WorkflowClaim> claims = [];
				for (int index = 0; index < repeats * checkpointsPerRepeat; index++)
				{
					string claimedId = $"fan-in-{(index % 2 == 0 ? "a" : "z")}-claimed-{index:D4}";
					await Store.CreateWorkflowAsync(NewCreateRequest(claimedId, []), cancellationToken).ConfigureAwait(true);
					claims.Add(await ClaimWorkflowAsync(claimedId, cancellationToken).ConfigureAwait(true));
				}

				string hotId = "fan-in-hot";
				string[] otherIds = [.. Enumerable.Range(0, FAN_IN_OTHER_TARGETS).Select(index => $"fan-in-{(index % 2 == 0 ? "a" : "z")}-other-{index:D2}")];
				foreach (string instanceId in otherIds.Prepend(hotId))
				{
					await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(true);
				}

				for (int repeat = 0; repeat < repeats; repeat++)
				{
					IReadOnlyList<WorkflowClaim> repeatClaims = [.. claims.Skip(repeat * checkpointsPerRepeat).Take(checkpointsPerRepeat)];
					bool isTimed = repeat >= FAN_IN_WARM_UP_REPEATS;
					FanInRepeat result = await RunFanInRepeatAsync(plan, hotId, otherIds, repeatClaims, isTimed ? sampler : null, cancellationToken).ConfigureAwait(true);
					if (isTimed)
					{
						timed.Add(result);
					}
				}
			}
			catch (OperationCanceledException) when (timeout.IsCancellationRequested && !TestContext.Current.CancellationToken.IsCancellationRequested)
			{
				timedOut = true;
			}

			if (timedOut || timed.Count == 0)
			{
				Note($"{plan.Label}: TIMED OUT after {FAN_IN_HARD_TIMEOUT_SECONDS} s, nothing to report.");
				if (sampler.Samples > 0)
				{
					Note(sampler.Describe());
				}

				return;
			}

			Note(string.Create(
				CultureInfo.InvariantCulture,
				$"{plan.Label}: {FAN_IN_CALLERS} callers x {plan.CallsPerCaller} calls ({timed[0].Calls} calls a repeat, {plan.Description}), median of {FAN_IN_TIMED_REPEATS} after {FAN_IN_WARM_UP_REPEATS} warm-up (milliseconds, not asserted): p50 {Median(timed.Select(repeat => repeat.P50)):0.0}, p95 {Median(timed.Select(repeat => repeat.P95)):0.0}, max {Median(timed.Select(repeat => repeat.Max)):0.0}, total {Median(timed.Select(repeat => repeat.Total)):0.0}; deadlocks {timed.Sum(repeat => repeat.Deadlocks)}, late key aborts {timed.Sum(repeat => repeat.LateKeys)}, other failures {timed.Sum(repeat => repeat.Failures)} (summed over the timed repeats)."));

			if (plan.ReportsKinds)
			{
				Note($"Fan-in by kind: {FormatKind("sends", [.. timed.Select(repeat => repeat.Sends)])}; {FormatKind("checkpoints", [.. timed.Select(repeat => repeat.Checkpoints)])}. Milliseconds, median over the timed repeats.");
			}

			Note(sampler.Describe());
		}
	}

	/// <summary>Formats the statistics of one kind of call for the line by kind, as a median over the timed repeats.</summary>
	private static string FormatKind(string name, List<KindStats> repeats)
		=> repeats[0].Calls == 0
			? string.Create(CultureInfo.InvariantCulture, $"{name} none (0 calls a repeat)")
			: string.Create(
				CultureInfo.InvariantCulture,
				$"{name} p50 {Median(repeats.Select(repeat => repeat.P50)):0.0}, p95 {Median(repeats.Select(repeat => repeat.P95)):0.0}, max {Median(repeats.Select(repeat => repeat.Max)):0.0} ({repeats[0].Calls} calls a repeat)");

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		NpgsqlConnectionStringBuilder lowered = new(fixture.ConnectionString)
		{
			Options = LOWERED_DEADLOCK_TIMEOUT_OPTION,
			IncludeErrorDetail = true,
			MaxPoolSize = MAX_POOL_SIZE,
		};

		_dataSource = new NpgsqlDataSourceBuilder(lowered.ConnectionString).Build();
		try
		{
			_deadlockTimeout = await ReadDeadlockTimeoutAsync(_dataSource).ConfigureAwait(false);
		}
		catch (PostgresException ex) when (string.Equals(ex.SqlState, INSUFFICIENT_PRIVILEGE_SQL_STATE, StringComparison.Ordinal))
		{
			// The role may not lower the setting for its session: run with the server's own value, which only makes a
			// deadlock slower to find, not harder.
			await _dataSource.DisposeAsync().ConfigureAwait(false);
			_ = lowered.Remove("Options");
			_dataSource = new NpgsqlDataSourceBuilder(lowered.ConnectionString).Build();
			_deadlockTimeout = await ReadDeadlockTimeoutAsync(_dataSource).ConfigureAwait(false);
		}

		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"stress-{Guid.NewGuid():N}",
			EnableListenNotify = false,

			// Every claim made in setup is held for the whole run.
			LeaseDuration = TimeSpan.FromMinutes(10),
		};

		_store = new PostgreSqlWorkflowStore(_dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_store is not null)
		{
			await _store.StopAsync(isForced: true).ConfigureAwait(false);
			await _store.DeleteAsync().ConfigureAwait(false);
			await _store.DisposeAsync().ConfigureAwait(false);
		}

		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	/// <summary>Gets the store under test. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Store => _store!;

	private static void AssertClean(StressReport report)
	{
		Note(report.Text);
		Assert.True(report.Failures.Count == 0, report.Text);
	}

	/// <summary>Runs every caller of one repeat of the fan-in measurement from one gate and summarises how their calls fared.</summary>
	private async Task<FanInRepeat> RunFanInRepeatAsync(FanInPlan plan, string hotId, string[] otherIds, IReadOnlyList<WorkflowClaim> claims, WaitSampler? sampler, CancellationToken cancellationToken)
	{
		int checkpointsPerCaller = plan.CheckpointsPerCaller;
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<Task<FanInCaller>> callers = [];
		for (int caller = 0; caller < FAN_IN_CALLERS; caller++)
		{
			IReadOnlyList<WorkflowClaim> callerClaims = [.. claims.Skip(caller * checkpointsPerCaller).Take(checkpointsPerCaller)];
			callers.Add(RunFanInCallerAsync(plan, gate.Task, caller, hotId, otherIds, callerClaims, cancellationToken));
		}

		sampler?.Start();
		long started = Stopwatch.GetTimestamp();
		gate.SetResult();
		FanInCaller[] results = await Task.WhenAll(callers).ConfigureAwait(false);
		double total = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

		// The sampler stops after the time is taken, so that stopping it is not part of the total. A caller never throws, so this is reached.
		if (sampler is not null)
		{
			await sampler.StopAsync().ConfigureAwait(false);
		}

		cancellationToken.ThrowIfCancellationRequested();

		List<double> latencies = [.. results.SelectMany(result => result.Latencies)];
		latencies.Sort();
		return new FanInRepeat(
			latencies.Count,
			Percentile(latencies, 50),
			Percentile(latencies, 95),
			latencies.Count == 0 ? 0 : latencies[^1],
			total,
			results.Sum(result => result.Deadlocks),
			results.Sum(result => result.LateKeys),
			results.Sum(result => result.Failures),
			SummariseKind([.. results.SelectMany(result => result.SendLatencies)]),
			SummariseKind([.. results.SelectMany(result => result.CheckpointLatencies)]));
	}

	/// <summary>Sorts the latencies of one kind of call and takes their statistics.</summary>
	private static KindStats SummariseKind(List<double> latencies)
	{
		latencies.Sort();
		return new KindStats(latencies.Count, Percentile(latencies, 50), Percentile(latencies, 95), latencies.Count == 0 ? 0 : latencies[^1]);
	}

	/// <summary>Makes the calls of one caller, one after the other, timing each, and counts how they end. It never throws, and stops when the run's token is cancelled.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The point of the measurement is to count every way a call can end; nothing may escape this method and hide the others.")]
	private async Task<FanInCaller> RunFanInCallerAsync(FanInPlan plan, Task gate, int caller, string hotId, string[] otherIds, IReadOnlyList<WorkflowClaim> claims, CancellationToken cancellationToken)
	{
		await gate.ConfigureAwait(false);

		List<double> latencies = [];
		List<double> sendLatencies = [];
		List<double> checkpointLatencies = [];
		int deadlocks = 0;
		int lateKeys = 0;
		int failures = 0;
		for (int call = 0; call < plan.CallsPerCaller; call++)
		{
			bool isCheckpoint = plan.IsCheckpoint(call);
			long started = Stopwatch.GetTimestamp();
			try
			{
				if (isCheckpoint)
				{
					WorkflowClaim claim = claims[call / plan.CheckpointEvery];
					WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(claim, WorkflowStatus.Running, [PlainEvent(hotId)], stepMessages: [], history: []);
					await Store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
				}
				else
				{
					await Store.SendMessagesAsync(BuildFanInSend(caller, call, hotId, otherIds), cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception ex)
			{
				if (cancellationToken.IsCancellationRequested)
				{
					break;
				}

				switch (ClassifyFanInFailure(ex))
				{
					case FanInFailure.Deadlock:
						deadlocks++;
						break;
					case FanInFailure.LateKey:
						lateKeys++;
						break;
					default:
						failures++;
						break;
				}
			}

			double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
			latencies.Add(elapsed);
			(isCheckpoint ? checkpointLatencies : sendLatencies).Add(elapsed);
		}

		return new FanInCaller(latencies, sendLatencies, checkpointLatencies, deadlocks, lateKeys, failures);
	}

	/// <summary>One message to the hot instance and to one to three other existing instances, the hot one at a place in the batch that follows the caller and the call.</summary>
	private static List<WorkflowOutboundMessage> BuildFanInSend(int caller, int call, string hotId, string[] otherIds)
	{
		int others = 1 + ((caller + call) % 3);
		List<WorkflowOutboundMessage> batch = [.. Enumerable.Range(0, others).Select(offset => PlainEvent(otherIds[((caller * FAN_IN_CALLS_PER_CALLER) + call + offset) % otherIds.Length]))];
		batch.Insert((caller + call) % (others + 1), PlainEvent(hotId));
		return batch;
	}

	private static FanInFailure ClassifyFanInFailure(Exception exception)
	{
		PostgresException? postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
		string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;
		if (string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal))
		{
			return FanInFailure.Deadlock;
		}

		return Recorder.IsLateKey(exception, postgres, sqlState) ? FanInFailure.LateKey : FanInFailure.Other;
	}

	private static double Percentile(List<double> sorted, double percent)
	{
		if (sorted.Count == 0)
		{
			return 0;
		}

		int rank = (int)Math.Ceiling(percent / 100d * sorted.Count);
		return sorted[Math.Clamp(rank - 1, 0, sorted.Count - 1)];
	}

	private static double Median(IEnumerable<double> values)
	{
		List<double> sorted = [.. values.Order()];
		return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
	}

	private async Task<double> MedianSendMillisecondsAsync(IReadOnlyList<WorkflowOutboundMessage> batch, CancellationToken cancellationToken)
	{
		List<double> milliseconds = [];
		for (int send = 0; send < FAN_OUT_WARM_UP_SENDS + FAN_OUT_TIMED_SENDS; send++)
		{
			long started = Stopwatch.GetTimestamp();
			await Store.SendMessagesAsync(batch, cancellationToken).ConfigureAwait(false);
			if (send >= FAN_OUT_WARM_UP_SENDS)
			{
				milliseconds.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
			}
		}

		milliseconds.Sort();
		return milliseconds[milliseconds.Count / 2];
	}

	private static void Note(string message)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(message);
		TestContext.Current.SendDiagnosticMessage(message);

		// A test that passes shows its output nowhere, so the report is also appended to the file the environment names, if it names one.
		TestReport.Write(message);
	}

	private static async Task<string> ReadDeadlockTimeoutAsync(NpgsqlDataSource dataSource)
	{
		NpgsqlCommand command = dataSource.CreateCommand("SHOW deadlock_timeout");
		await using (command.ConfigureAwait(false))
		{
			object? value = await command.ExecuteScalarAsync().ConfigureAwait(false);
			return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "unknown";
		}
	}

	/// <summary>Runs a plan to the end and reports it.</summary>
	/// <param name="name">What the plan measures, for the report.</param>
	/// <param name="shapes">The shapes each round holds.</param>
	/// <param name="rounds">How many rounds to run.</param>
	/// <param name="terminalCount">How many finished instances, each with an outstanding claimed step, a round needs.</param>
	/// <param name="lateKeyCeiling">How many calls may end in a late-key abort before the run fails.</param>
	/// <param name="testToken">The test's own cancellation token.</param>
	private async Task<StressReport> RunAsync(string name, Shape shapes, int rounds, int terminalCount, int lateKeyCeiling, CancellationToken testToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(testToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(HARD_TIMEOUT_SECONDS));
		CancellationToken cancellationToken = timeout.Token;

		Recorder recorder = new(shapes);
		Stopwatch clock = Stopwatch.StartNew();
		TimeSpan setup = TimeSpan.Zero;

		try
		{
			await WarmPoolAsync(cancellationToken).ConfigureAwait(false);

			// All setup first. A claim takes whichever instance is claimable, so nothing but the instance just created may
			// exist while one is made, which a round's own leftovers would break.
			List<RoundPlan> plans = [];
			for (int round = 0; round < rounds; round++)
			{
				plans.Add(await PrepareRoundAsync(round, shapes, terminalCount, cancellationToken).ConfigureAwait(false));
			}

			setup = clock.Elapsed;
			clock.Restart();

			foreach (RoundPlan plan in plans)
			{
				await RunRoundAsync(plan, shapes, recorder, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !testToken.IsCancellationRequested)
		{
			recorder.MarkTimedOut();
		}

		return recorder.Complete(name, rounds, setup, clock.Elapsed, _deadlockTimeout, lateKeyCeiling);
	}

	/// <summary>
	/// Opens the connections a round needs before the first round, so that no round starts with its calls waiting for
	/// connections to be made.
	/// </summary>
	private async Task WarmPoolAsync(CancellationToken cancellationToken)
	{
		List<NpgsqlConnection> held = [];
		try
		{
			for (int index = 0; index < WARM_CONNECTIONS; index++)
			{
				held.Add(await _dataSource!.OpenConnectionAsync(cancellationToken).ConfigureAwait(false));
			}
		}
		finally
		{
			foreach (NpgsqlConnection connection in held)
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	#region Setup

	private async Task<RoundPlan> PrepareRoundAsync(int round, Shape shapes, int terminalCount, CancellationToken cancellationToken)
	{
		List<TerminalSlot> terminals = [];
		if (shapes.HasFlag(Shape.Replaces) || shapes.HasFlag(Shape.StepCompletions))
		{
			for (int index = 0; index < terminalCount; index++)
			{
				terminals.Add(await PrepareTerminalAsync($"r{round}-finished{index}", cancellationToken).ConfigureAwait(false));
			}
		}

		List<ParentSlot> bootstrapParents = await PrepareParentsAsync(shapes.HasFlag(Shape.BootstrapCheckpoints) ? BOOTSTRAP_PARENT_COUNT : 0, $"r{round}-bootstrapper", cancellationToken).ConfigureAwait(false);
		List<ParentSlot> mutualParents = await PrepareParentsAsync(shapes.HasFlag(Shape.MutualCheckpoints) ? MUTUAL_PARENT_COUNT : 0, $"r{round}-mutual", cancellationToken).ConfigureAwait(false);
		List<ParentSlot> eventParents = await PrepareParentsAsync(shapes.HasFlag(Shape.EventCheckpoints) ? 1 : 0, $"r{round}-eventful", cancellationToken).ConfigureAwait(false);

		return new RoundPlan(
			round,
			terminals,
			bootstrapParents,
			mutualParents,
			eventParents.Count == 0 ? null : eventParents[0],
			[.. Enumerable.Range(0, FRESH_ID_COUNT).Select(index => $"r{round}-fresh{index}")],
			[.. Enumerable.Range(0, CHILD_ID_COUNT).Select(index => $"r{round}-child{index}")],
			[.. Enumerable.Range(0, ENTITY_ID_COUNT).Select(index => EntityInstanceId.Format(ENTITY_NAME, $"r{round}-key{index}"))]);
	}

	private async Task<List<ParentSlot>> PrepareParentsAsync(int count, string prefix, CancellationToken cancellationToken)
	{
		List<ParentSlot> parents = [];
		for (int index = 0; index < count; index++)
		{
			string instanceId = $"{prefix}{index}";
			await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(false);
			parents.Add(new ParentSlot(instanceId, await ClaimWorkflowAsync(instanceId, cancellationToken).ConfigureAwait(false)));
		}

		return parents;
	}

	/// <summary>
	/// Makes an instance that has finished as <see cref="WorkflowStatus.Failed"/> with a long history and one scheduled
	/// step that is claimed and still outstanding: what a replacing create and a step completion meet.
	/// </summary>
	private async Task<TerminalSlot> PrepareTerminalAsync(string instanceId, CancellationToken cancellationToken)
	{
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimWorkflowAsync(instanceId, cancellationToken).ConfigureAwait(false);

		// The history is what the replace deletes between taking the instance row and deleting the step: the longer it is,
		// the wider the window in which a step completion can take the step row.
		WorkflowHistoryEnvelope[] history = [.. Enumerable.Range(0, HISTORY_EVENTS_PER_TERMINAL_INSTANCE)
			.Select(index => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = HISTORY_PAYLOAD })];
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(claim, WorkflowStatus.Failed, workflowMessages: [], stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = STEP_SCHEDULED_PAYLOAD }], history),
			cancellationToken).ConfigureAwait(false);

		StepClaim? step = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (step is null || !string.Equals(step.InstanceId, instanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim the step of '{instanceId}' and got '{step?.InstanceId ?? "nothing"}'.");
		}

		return new TerminalSlot(instanceId, step);
	}

	private async Task<WorkflowClaim> ClaimWorkflowAsync(string expectedInstanceId, CancellationToken cancellationToken)
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (claim is null || !string.Equals(claim.InstanceId, expectedInstanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim '{expectedInstanceId}' and got '{claim?.InstanceId ?? "nothing"}': the hub held an instance it should not.");
		}

		return claim;
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId, IReadOnlyList<WorkflowStatus> dedupeStatuses) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = START_PAYLOAD,
		DedupeStatuses = dedupeStatuses,
	};

	private static WorkflowStoreCheckpoint BuildCheckpoint(
		WorkflowClaim claim,
		WorkflowStatus status,
		IReadOnlyList<WorkflowOutboundMessage> workflowMessages,
		IReadOnlyList<WorkflowOutboundMessage> stepMessages,
		IReadOnlyList<WorkflowHistoryEnvelope> history) => new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = history,
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = workflowMessages,
			TimerMessages = [],
			StepMessages = stepMessages,
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = WORKFLOW_NAME,
				Version = VERSION,
				Status = status,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CompletedTime = status == WorkflowStatus.Running ? null : DateTime.UtcNow,
			},
		};

	#endregion

	#region Rounds

	/// <summary>
	/// Starts every call of a round from one gate and waits for all of them. The calls of one round overlap; two rounds never do,
	/// so nothing is in flight when the next one starts.
	/// </summary>
	private async Task RunRoundAsync(RoundPlan round, Shape shapes, Recorder recorder, CancellationToken cancellationToken)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<Task> tasks = [];
		int slot = 0;

		if (shapes.HasFlag(Shape.BatchedSends))
		{
			for (int variant = 0; variant < 3; variant++)
			{
				IReadOnlyList<WorkflowOutboundMessage> batch = BuildBatchedSend(round, variant);
				string key = $"batch{variant}";
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BatchedSends, round.Number, key, Allowed.Nothing, () => Store.SendMessagesAsync(batch, cancellationToken), cancellationToken)));
			}
		}

		if (shapes.HasFlag(Shape.BootstrapSends))
		{
			IReadOnlyList<WorkflowOutboundMessage> batch = BuildBootstrapSend(round);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BootstrapSends, round.Number, "bootstrap-batch", Allowed.Nothing, () => Store.SendMessagesAsync(batch, cancellationToken), cancellationToken)));
		}

		if (shapes.HasFlag(Shape.Creates))
		{
			foreach (string freshId in round.FreshIds)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.Creates, round.Number, freshId, Allowed.Nothing, () => Store.CreateWorkflowAsync(NewCreateRequest(freshId, []), cancellationToken), cancellationToken)));
			}

			// The first child is also started by the bootstraps, which may create it first: a lost creation is not a failure.
			string childId = round.ChildIds.Order(StringComparer.Ordinal).First();
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.Creates, round.Number, childId, Allowed.InstanceExists, () => Store.CreateWorkflowAsync(NewCreateRequest(childId, []), cancellationToken), cancellationToken)));
		}

		foreach (TerminalSlot terminal in round.Terminals)
		{
			Func<Task> replace = () => recorder.RunAsync(Shape.Replaces, round.Number, terminal.InstanceId, Allowed.Nothing, () => Store.CreateWorkflowAsync(NewCreateRequest(terminal.InstanceId, [WorkflowStatus.Failed]), cancellationToken), cancellationToken);
			Func<Task> complete = () => recorder.RunAsync(Shape.StepCompletions, round.Number, terminal.InstanceId, Allowed.StepMissing, () => Store.CompleteStepAsync(BuildCompletion(terminal), cancellationToken), cancellationToken);

			// Which of the two is released first alternates, so neither shape always has the head start.
			bool replaceFirst = round.Number % 2 == 0;
			if (shapes.HasFlag(Shape.Replaces) && replaceFirst)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), replace));
			}

			if (shapes.HasFlag(Shape.StepCompletions))
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), complete));
			}

			if (shapes.HasFlag(Shape.Replaces) && !replaceFirst)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), replace));
			}
		}

		for (int index = 0; index < round.BootstrapParents.Count; index++)
		{
			// The first parent starts its children ascending, the second descending: guaranteed opposite orders.
			ParentSlot parent = round.BootstrapParents[index];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(parent.Claim, WorkflowStatus.Running, BuildBootstrapMessages(round, descending: index % 2 == 1), stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BootstrapCheckpoints, round.Number, parent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		for (int index = 0; index < round.MutualParents.Count; index++)
		{
			// Each parent messages the other two, next one first for the first parent, and so on around the ring, so that every
			// pair of parents messages each other and the three together form a cycle too.
			ParentSlot parent = round.MutualParents[index];
			string[] targets = [.. Enumerable.Range(1, round.MutualParents.Count - 1).Select(offset => round.MutualParents[(index + offset) % round.MutualParents.Count].InstanceId)];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(parent.Claim, WorkflowStatus.Running, [.. targets.Select(PlainEvent)], stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.MutualCheckpoints, round.Number, parent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		if (round.EventParent is { } eventParent)
		{
			string[] targets = [.. round.Terminals.Select(terminal => terminal.InstanceId).Concat(round.FreshIds).Concat(round.ChildIds).Order(StringComparer.Ordinal).Reverse()];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(eventParent.Claim, WorkflowStatus.Running, [.. targets.Select(PlainEvent)], stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.EventCheckpoints, round.Number, eventParent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		recorder.Planned(tasks.Count);
		gate.SetResult();
		await Task.WhenAll(tasks).ConfigureAwait(false);
	}

	private static async Task StartGatedAsync(Task gate, int jitterMicroseconds, Func<Task> call)
	{
		await gate.ConfigureAwait(false);
		SpinFor(jitterMicroseconds);
		await call().ConfigureAwait(false);
	}

	/// <summary>
	/// A start offset in microseconds, from zero to just over a millisecond, that follows the round and the call's place in it,
	/// so that two calls meet at a different relative offset in each round.
	/// </summary>
	private static int Jitter(int round, int slot) => ((round * 7) + (slot * 5)) % 13 * 110;

	private static void SpinFor(int microseconds)
	{
		long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * microseconds / 1_000_000);
		while (Stopwatch.GetTimestamp() < until)
		{
			Thread.SpinWait(8);
		}
	}

	private static StepCompletion BuildCompletion(TerminalSlot terminal) => new()
	{
		MessageId = terminal.Step.MessageId,
		LockToken = terminal.Step.LockToken,
		Response = new WorkflowOutboundMessage { TargetInstanceId = terminal.InstanceId, Payload = STEP_COMPLETED_PAYLOAD },
	};

	/// <summary>
	/// One message to every target id, in the order of the variant: ascending, descending, or ascending rotated by the round.
	/// An entity is signalled with a bootstrap, as a sender outside the engine must; a finished instance is sent a rewind in
	/// the descending batch.
	/// </summary>
	private static List<WorkflowOutboundMessage> BuildBatchedSend(RoundPlan round, int variant)
	{
		string[] ordered = [.. round.SendTargets.Order(StringComparer.Ordinal)];
		if (variant == 1)
		{
			Array.Reverse(ordered);
		}
		else if (variant == 2 && ordered.Length > 0)
		{
			int by = (round.Number + 1) % ordered.Length;
			ordered = [.. ordered.Skip(by), .. ordered.Take(by)];
		}

		return [.. ordered.Select(id => EntityInstanceId.IsEntity(id)
			? EntitySignal(id)
			: new WorkflowOutboundMessage { TargetInstanceId = id, Payload = EVENT_PAYLOAD, RevivesTerminalInstance = variant == 1 && round.Terminals.Any(terminal => terminal.InstanceId == id) })];
	}

	/// <summary>A batch that starts the children and signals the entities, both in descending order, and sends to the ids that are missing.</summary>
	private static List<WorkflowOutboundMessage> BuildBootstrapSend(RoundPlan round) =>
	[
		.. round.ChildIds.Order(StringComparer.Ordinal).Reverse().Select(ChildStart),
		.. round.EntityIds.Order(StringComparer.Ordinal).Reverse().Select(EntitySignal),
		.. round.FreshIds.Select(PlainEvent),
	];

	/// <summary>What a parent's checkpoint sends: the children it starts and the entities it signals, ascending or descending.</summary>
	private static List<WorkflowOutboundMessage> BuildBootstrapMessages(RoundPlan round, bool descending)
	{
		IEnumerable<string> children = round.ChildIds.Order(StringComparer.Ordinal);
		IEnumerable<string> entities = round.EntityIds.Order(StringComparer.Ordinal);
		if (descending)
		{
			children = children.Reverse();
			entities = entities.Reverse();
		}

		return [.. children.Select(ChildStart), .. entities.Select(EntitySignal)];
	}

	private static WorkflowOutboundMessage PlainEvent(string instanceId) => new() { TargetInstanceId = instanceId, Payload = EVENT_PAYLOAD };

	private static WorkflowOutboundMessage ChildStart(string instanceId) => new() { TargetInstanceId = instanceId, Payload = START_PAYLOAD, TargetInstanceBootstrap = NewBootstrap(WORKFLOW_NAME) };

	private static WorkflowOutboundMessage EntitySignal(string instanceId) => new() { TargetInstanceId = instanceId, Payload = EVENT_PAYLOAD, TargetInstanceBootstrap = NewBootstrap(ENTITY_NAME) };

	private static WorkflowInstanceBootstrap NewBootstrap(string name) => new()
	{
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = name,
		Version = VERSION,
	};

	#endregion

	#region Measurement

	/// <summary>How a failed call of the fan-in measurement is counted.</summary>
	private enum FanInFailure
	{
		/// <summary>A deadlock, SQLSTATE <c>40P01</c>.</summary>
		Deadlock,

		/// <summary>A late-key abort: the call met a late key in each of its five attempts.</summary>
		LateKey,

		/// <summary>Anything else.</summary>
		Other,
	}

	/// <summary>What one variant of the fan-in measurement does.</summary>
	/// <param name="Label">The text each line of the variant begins with.</param>
	/// <param name="CallsPerCaller">How many calls each caller makes in a repeat.</param>
	/// <param name="CheckpointEvery">Every how many calls a caller makes a checkpoint and not a send: 1 for every call, 0 for none.</param>
	/// <param name="Description">How the line says what the calls are.</param>
	/// <param name="ReportsKinds">Whether the variant also prints its statistics by kind of call.</param>
	private sealed record FanInPlan(string Label, int CallsPerCaller, int CheckpointEvery, string Description, bool ReportsKinds)
	{
		/// <summary>Gets how many checkpoints each caller makes in a repeat, which is how many claims it needs.</summary>
		public int CheckpointsPerCaller => CheckpointEvery == 0 ? 0 : CallsPerCaller / CheckpointEvery;

		/// <summary>Tells whether the call of that number, counted from zero, is a checkpoint.</summary>
		/// <param name="call">The number of the call.</param>
		/// <returns><see langword="true"/> for a checkpoint; <see langword="false"/> for a send.</returns>
		public bool IsCheckpoint(int call) => CheckpointEvery > 0 && call % CheckpointEvery == CheckpointEvery - 1;
	}

	/// <summary>How the calls of one caller of the fan-in measurement fared.</summary>
	/// <param name="Latencies">The latency of every call in milliseconds, a failed call's included.</param>
	/// <param name="SendLatencies">The latencies of the sends among them.</param>
	/// <param name="CheckpointLatencies">The latencies of the checkpoints among them.</param>
	/// <param name="Deadlocks">How many calls ended in a deadlock.</param>
	/// <param name="LateKeys">How many calls ended in a late-key abort.</param>
	/// <param name="Failures">How many calls ended in any other failure.</param>
	private sealed record FanInCaller(List<double> Latencies, List<double> SendLatencies, List<double> CheckpointLatencies, int Deadlocks, int LateKeys, int Failures);

	/// <summary>The latency statistics of one kind of call in one repeat, in milliseconds.</summary>
	/// <param name="Calls">How many calls of the kind the repeat made.</param>
	/// <param name="P50">The 50th percentile of their latencies.</param>
	/// <param name="P95">The 95th percentile of their latencies.</param>
	/// <param name="Max">The longest of them.</param>
	private sealed record KindStats(int Calls, double P50, double P95, double Max);

	/// <summary>The statistics of one repeat of the fan-in measurement, in milliseconds.</summary>
	/// <param name="Calls">How many calls the repeat made.</param>
	/// <param name="P50">The 50th percentile of the calls' latencies.</param>
	/// <param name="P95">The 95th percentile of the calls' latencies.</param>
	/// <param name="Max">The longest call.</param>
	/// <param name="Total">How long all the calls took, from the gate to the last.</param>
	/// <param name="Deadlocks">How many calls ended in a deadlock.</param>
	/// <param name="LateKeys">How many calls ended in a late-key abort.</param>
	/// <param name="Failures">How many calls ended in any other failure.</param>
	/// <param name="Sends">The statistics of the sends among the calls.</param>
	/// <param name="Checkpoints">The statistics of the checkpoints among the calls.</param>
	private sealed record FanInRepeat(int Calls, double P50, double P95, double Max, double Total, int Deadlocks, int LateKeys, int Failures, KindStats Sends, KindStats Checkpoints);

	/// <summary>
	/// Polls <c>pg_stat_activity</c> from a connection of its own, which it opens from the container's connection string and not from
	/// the store's data source, every few milliseconds while the calls of a repeat run, and counts what each backend that is inside a
	/// send or a checkpoint is waiting for. A call's backend is recognised by its query, which the store issues as
	/// <c>CALL WORKFLOW.SP_SEND_MESSAGES(...)</c> or <c>CALL WORKFLOW.SP_CHECKPOINT_WORKFLOW(...)</c> in upper case, and the match ignores case anyway.
	/// A backend that is idle keeps the text of its last query, so only a backend that is not idle counts as inside a call. The sampler
	/// never throws: a failed poll is counted, and the first message is kept for the report.
	/// </summary>
	/// <param name="connectionString">The connection string of the container's database.</param>
	private sealed class WaitSampler(string connectionString) : IAsyncDisposable
	{
		private const string POLL_SQL = """
			SELECT CASE WHEN A.QUERY ILIKE '%sp\_send\_messages%' THEN 'SP_SEND_MESSAGES' ELSE 'SP_CHECKPOINT_WORKFLOW' END,
				A.STATE,
				A.WAIT_EVENT_TYPE,
				A.WAIT_EVENT,
				CASE WHEN A.WAIT_EVENT_TYPE = 'Lock' THEN COALESCE(CARDINALITY(PG_BLOCKING_PIDS(A.PID)), 0) > 0 ELSE FALSE END
			FROM PG_STAT_ACTIVITY A
			WHERE A.DATNAME = CURRENT_DATABASE()
				AND A.PID <> PG_BACKEND_PID()
				AND A.STATE <> 'idle'
				AND (A.QUERY ILIKE '%sp\_send\_messages%' OR A.QUERY ILIKE '%sp\_checkpoint\_workflow%')
			""";

		private const string RUNNING = "running";

		private readonly Dictionary<(string Procedure, string Wait), int> _counts = [];
		private readonly Dictionary<string, int> _procedureSamples = [];
		private readonly Dictionary<string, int> _states = [];
		private NpgsqlConnection? _connection;
		private CancellationTokenSource? _stop;
		private Task _running = Task.CompletedTask;
		private long _blockedTotal;
		private int _blockedMax;
		private int _polls;
		private int _allPolls;
		private int _failures;
		private string? _firstFailure;

		/// <summary>Gets how many backends inside a call the polls have seen in all.</summary>
		public int Samples { get; private set; }

		/// <summary>Opens the sampler's connection, so that the cost of opening it is not paid during a repeat. A failure is counted, not thrown.</summary>
		/// <param name="cancellationToken">Cancels the open.</param>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sampler is a diagnostic: nothing it meets may fail the measurement, and every failure is counted and printed.")]
		public async Task OpenAsync(CancellationToken cancellationToken)
		{
			try
			{
				await EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				RecordFailure(ex);
			}
		}

		/// <summary>Starts polling in the background, until <see cref="StopAsync"/>.</summary>
		public void Start()
		{
			_stop = new CancellationTokenSource();
			_running = RunAsync(_stop.Token);
		}

		/// <summary>Stops polling and waits for the poll in progress to end.</summary>
		public async Task StopAsync()
		{
			if (_stop is null)
			{
				return;
			}

			await _stop.CancelAsync().ConfigureAwait(false);
			await _running.ConfigureAwait(false);
			_stop.Dispose();
			_stop = null;
		}

		/// <summary>Writes the block that says what the backends inside a call were waiting for.</summary>
		/// <returns>The lines of the block, in one string.</returns>
		public string Describe()
		{
			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"Fan-in waits (samples of backends inside a call; {Samples} samples):");
			if (Samples == 0)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  no backend inside a call was seen in {_allPolls} polls: the match or the connection is wrong, or the calls were too short for a poll to meet one.");
			}

			foreach (KeyValuePair<(string Procedure, string Wait), int> entry in _counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.Procedure, StringComparer.Ordinal).ThenBy(pair => pair.Key.Wait, StringComparer.Ordinal).Take(FAN_IN_WAIT_LINES))
			{
				double percent = 100d * entry.Value / _procedureSamples[entry.Key.Procedure];
				text.AppendLine(CultureInfo.InvariantCulture, $"  {entry.Key.Procedure}: {entry.Key.Wait}: {entry.Value} ({percent:0.0}%)");
			}

			double mean = _polls == 0 ? 0 : (double)_blockedTotal / _polls;
			string states = string.Join(", ", _states.OrderByDescending(pair => pair.Value).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}")));
			text.AppendLine(CultureInfo.InvariantCulture, $"  Backends blocked by another at one poll: mean {mean:0.0}, max {_blockedMax} (over {_polls} polls with a call running; states seen: {(states.Length == 0 ? "none" : states)}).");
			text.Append(CultureInfo.InvariantCulture, $"  sampler failed {_failures} times");
			if (_firstFailure is not null)
			{
				text.Append(CultureInfo.InvariantCulture, $": {_firstFailure}");
			}

			return text.ToString();
		}

		/// <inheritdoc/>
		public async ValueTask DisposeAsync()
		{
			await StopAsync().ConfigureAwait(false);
			if (_connection is not null)
			{
				await _connection.DisposeAsync().ConfigureAwait(false);
				_connection = null;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sampler is a diagnostic: nothing it meets may fail the measurement, and every failure is counted and printed.")]
		private async Task RunAsync(CancellationToken stop)
		{
			while (!stop.IsCancellationRequested && Samples < FAN_IN_SAMPLE_CAP)
			{
				int delay = FAN_IN_SAMPLE_INTERVAL_MILLISECONDS;
				try
				{
					await PollAsync(stop).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (stop.IsCancellationRequested)
				{
					break;
				}
				catch (Exception ex)
				{
					RecordFailure(ex);

					// A failure that persists (a refused connection, say) must not turn into a storm of reconnects against the server under test.
					delay = FAN_IN_SAMPLER_BACKOFF_MILLISECONDS;
				}

				try
				{
					await Task.Delay(delay, stop).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					break;
				}
			}
		}

		private async Task PollAsync(CancellationToken cancellationToken)
		{
			await EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(POLL_SQL, _connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					int insideCall = 0;
					int blocked = 0;
					while (Samples < FAN_IN_SAMPLE_CAP && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						string procedure = reader.GetString(0);
						string state = reader.GetString(1);
						string? eventType = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2);
						string? waitEvent = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3);
						string wait = waitEvent is null ? RUNNING : $"{eventType}/{waitEvent}";

						_counts[(procedure, wait)] = _counts.GetValueOrDefault((procedure, wait)) + 1;
						_procedureSamples[procedure] = _procedureSamples.GetValueOrDefault(procedure) + 1;
						_states[state] = _states.GetValueOrDefault(state) + 1;
						Samples++;
						insideCall++;
						if (reader.GetBoolean(4))
						{
							blocked++;
						}
					}

					_allPolls++;
					if (insideCall > 0)
					{
						_polls++;
						_blockedTotal += blocked;
						_blockedMax = Math.Max(_blockedMax, blocked);
					}
				}
			}
		}

		private async Task EnsureOpenAsync(CancellationToken cancellationToken)
		{
			if (_connection is { State: System.Data.ConnectionState.Open })
			{
				return;
			}

			if (_connection is not null)
			{
				await _connection.DisposeAsync().ConfigureAwait(false);
				_connection = null;
			}

			NpgsqlConnectionStringBuilder builder = new(connectionString)
			{
				Pooling = false,
				ApplicationName = "fan-in-sampler",
				CommandTimeout = FAN_IN_SAMPLER_TIMEOUT_SECONDS,
				Timeout = FAN_IN_SAMPLER_TIMEOUT_SECONDS,
			};
			NpgsqlConnection connection = new(builder.ConnectionString);
			try
			{
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			_connection = connection;
		}

		private void RecordFailure(Exception exception)
		{
			_failures++;
			_firstFailure ??= exception.Message.ReplaceLineEndings(" ");
		}
	}

	/// <summary>A finished instance and the claimed step it left outstanding.</summary>
	/// <param name="InstanceId">The instance id.</param>
	/// <param name="Step">The claim on its step, held with a lease that outlasts the run.</param>
	private sealed record TerminalSlot(string InstanceId, StepClaim Step);

	/// <summary>A running instance claimed in setup, whose checkpoint a round makes.</summary>
	/// <param name="InstanceId">The instance id.</param>
	/// <param name="Claim">The claim, held with a lease that outlasts the run.</param>
	private sealed record ParentSlot(string InstanceId, WorkflowClaim Claim);

	/// <summary>What one round works on: the prepared instances and the ids that have no instance when it starts.</summary>
	/// <param name="Number">The round's number, from zero.</param>
	/// <param name="Terminals">The finished instances with an outstanding step.</param>
	/// <param name="BootstrapParents">The claimed instances whose checkpoints start the children and the entities.</param>
	/// <param name="MutualParents">The claimed instances whose checkpoints message each other.</param>
	/// <param name="EventParent">The claimed instance whose checkpoint messages existing and missing ids, if the plan has one.</param>
	/// <param name="FreshIds">Ids that no instance has, created by the plan's creates and sent to by its sends.</param>
	/// <param name="ChildIds">Ids that no instance has, started as sub-workflows by bootstraps.</param>
	/// <param name="EntityIds">Entity-shaped ids that no instance has, signalled with a bootstrap.</param>
	private sealed record RoundPlan(
		int Number,
		IReadOnlyList<TerminalSlot> Terminals,
		IReadOnlyList<ParentSlot> BootstrapParents,
		IReadOnlyList<ParentSlot> MutualParents,
		ParentSlot? EventParent,
		IReadOnlyList<string> FreshIds,
		IReadOnlyList<string> ChildIds,
		IReadOnlyList<string> EntityIds)
	{
		/// <summary>Gets every id the batched sends address: finished and running instances, and the ids that are missing.</summary>
		public IReadOnlyList<string> SendTargets =>
		[
			.. Terminals.Select(terminal => terminal.InstanceId),
			.. BootstrapParents.Select(parent => parent.InstanceId),
			.. MutualParents.Select(parent => parent.InstanceId),
			.. EventParent is null ? [] : new[] { EventParent.InstanceId },
			.. FreshIds,
			.. ChildIds,
			.. EntityIds,
		];
	}

	/// <summary>When a call ran, on the monotonic clock.</summary>
	/// <param name="Shape">The shape the call belongs to.</param>
	/// <param name="Round">The round it ran in.</param>
	/// <param name="Key">What identifies it within its round and shape.</param>
	/// <param name="Start">The timestamp at which it began.</param>
	/// <param name="End">The timestamp at which it ended.</param>
	private sealed record CallInterval(Shape Shape, int Round, string Key, long Start, long End);

	/// <summary>What a run found, with the text that prints it.</summary>
	/// <param name="Failures">What makes the run fail, empty for a clean run: a deadlock, an unexpected exception, a timeout, or a plan that did not run.</param>
	/// <param name="Text">The full report: the verdict, the counts per shape, and the details of the first deadlock and the first unexpected exceptions.</param>
	private sealed record StressReport(IReadOnlyList<string> Failures, string Text);

	/// <summary>The counts of one shape. Written by many tasks, read after they finish.</summary>
	private sealed class ShapeTally
	{
		private int _calls;
		private int _succeeded;
		private int _expected;
		private int _deadlocks;
		private int _lateKeys;
		private int _unexpected;

		public int Calls => Volatile.Read(ref _calls);

		public int Succeeded => Volatile.Read(ref _succeeded);

		public int Expected => Volatile.Read(ref _expected);

		public int Deadlocks => Volatile.Read(ref _deadlocks);

		public int LateKeys => Volatile.Read(ref _lateKeys);

		public int Unexpected => Volatile.Read(ref _unexpected);

		public void Call() => Interlocked.Increment(ref _calls);

		public void Succeed() => Interlocked.Increment(ref _succeeded);

		public void Expect() => Interlocked.Increment(ref _expected);

		public void Deadlock() => Interlocked.Increment(ref _deadlocks);

		public void LateKey() => Interlocked.Increment(ref _lateKeys);

		public void Fail() => Interlocked.Increment(ref _unexpected);
	}

	/// <summary>Runs the calls of a plan, classifies how each ends, and writes the report.</summary>
	private sealed class Recorder
	{
		private const int KEPT_UNEXPECTED_DETAILS = 5;

		private readonly Dictionary<Shape, ShapeTally> _tallies;
		private readonly ConcurrentQueue<string> _deadlockDetails = new();
		private readonly ConcurrentQueue<string> _lateKeyDetails = new();
		private readonly ConcurrentQueue<string> _unexpectedDetails = new();
		private readonly ConcurrentQueue<CallInterval> _intervals = new();
		private int _plannedCalls;
		private int _timedOut;

		public Recorder(Shape shapes) => _tallies = Enum.GetValues<Shape>()
			.Where(shape => shape != Shape.None && shapes.HasFlag(shape))
			.ToDictionary(shape => shape, _ => new ShapeTally());

		public void MarkTimedOut() => Volatile.Write(ref _timedOut, 1);

		/// <summary>Counts the tasks a round is about to release, so that a plan whose tasks did not all run is told apart from a clean one.</summary>
		/// <param name="count">The number of tasks of the round.</param>
		public void Planned(int count) => _ = Interlocked.Add(ref _plannedCalls, count);

		/// <summary>Runs one store call and records how it ended.</summary>
		/// <param name="shape">The shape the call belongs to.</param>
		/// <param name="round">The round it runs in.</param>
		/// <param name="key">What identifies it within its round and shape.</param>
		/// <param name="allowed">The one failure this call may end with.</param>
		/// <param name="call">The call.</param>
		/// <param name="cancellationToken">The run's token, whose cancellation is the hard timeout.</param>
		/// <returns>A task completing when the call has ended and been recorded; it never faults.</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The point of the run is to count every way a store call can end; nothing may escape this method and hide the others.")]
		public async Task RunAsync(Shape shape, int round, string key, Allowed allowed, Func<Task> call, CancellationToken cancellationToken)
		{
			ShapeTally tally = _tallies[shape];
			tally.Call();
			long started = Stopwatch.GetTimestamp();
			try
			{
				await call().ConfigureAwait(false);
				tally.Succeed();
			}
			catch (Exception ex)
			{
				if (cancellationToken.IsCancellationRequested)
				{
					MarkTimedOut();
				}
				else
				{
					Classify(tally, shape, round, key, allowed, ex);
				}
			}
			finally
			{
				_intervals.Enqueue(new CallInterval(shape, round, key, started, Stopwatch.GetTimestamp()));
			}
		}

		/// <summary>Writes the report of a finished run.</summary>
		/// <param name="name">What the plan measures.</param>
		/// <param name="rounds">The rounds it was given.</param>
		/// <param name="setup">How long setup took.</param>
		/// <param name="stress">How long the rounds took.</param>
		/// <param name="deadlockTimeout">The <c>deadlock_timeout</c> the sessions ran with.</param>
		/// <param name="lateKeyCeiling">How many calls may end in a late-key abort before the run fails.</param>
		public StressReport Complete(string name, int rounds, TimeSpan setup, TimeSpan stress, string deadlockTimeout, int lateKeyCeiling)
		{
			List<string> failures = [];
			int deadlocks = _tallies.Values.Sum(tally => tally.Deadlocks);
			int lateKeys = _tallies.Values.Sum(tally => tally.LateKeys);
			int unexpected = _tallies.Values.Sum(tally => tally.Unexpected);
			int calls = _tallies.Values.Sum(tally => tally.Calls);
			(int peak, int pairs, int overlappingPairs) = Overlap();

			if (Volatile.Read(ref _timedOut) != 0)
			{
				failures.Add($"TIMED OUT after {HARD_TIMEOUT_SECONDS} s: a call never returned, a possible hang on a lock wait that no deadlock check resolves.");
			}

			if (deadlocks > 0)
			{
				failures.Add($"{deadlocks} DEADLOCK(S) (SQLSTATE {DEADLOCK_SQL_STATE}).");
			}

			if (lateKeys > lateKeyCeiling)
			{
				failures.Add($"{lateKeys} LATE KEY abort(s) (SQLSTATE {LATE_KEY_SQL_STATE}, message beginning '{LATE_KEY_MESSAGE_PREFIX}'), more than the {lateKeyCeiling} this test allows (a call ends this way only after five attempts, each of which met a late key).");
			}

			if (unexpected > 0)
			{
				failures.Add($"{unexpected} UNEXPECTED store exception(s).");
			}

			if (failures.Count == 0)
			{
				// A clean count means something only if the calls ran, and ran at the same time.
				if (calls != Volatile.Read(ref _plannedCalls))
				{
					failures.Add($"NOT A MEASUREMENT: {Volatile.Read(ref _plannedCalls)} calls were planned and {calls} ran.");
				}

				if (peak < 2)
				{
					failures.Add("NOT A MEASUREMENT: no two calls were ever in flight at the same time.");
				}

				foreach ((Shape shape, ShapeTally tally) in _tallies)
				{
					int completed = shape == Shape.StepCompletions ? tally.Succeeded + tally.Expected : tally.Succeeded;
					if (completed == 0)
					{
						failures.Add($"NOT A MEASUREMENT: no {shape} call completed.");
					}
				}
			}

			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"Concurrency stress '{name}': {(failures.Count == 0 ? "clean" : "FAILED")}.");
			foreach (string failure in failures)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  {failure}");
			}

			double millisecondsPerCall = calls == 0 ? 0 : stress.TotalMilliseconds / calls;
			text.AppendLine(CultureInfo.InvariantCulture, $"  {rounds} rounds, {calls} calls; setup {setup.TotalSeconds:0.0} s, rounds {stress.TotalSeconds:0.0} s ({millisecondsPerCall:0.0} ms per call); deadlock_timeout {deadlockTimeout}.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  Deadlocks {deadlocks}; late key aborts {lateKeys} (at most {lateKeyCeiling} allowed); unexpected {unexpected}.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  Overlap: at most {peak} calls in flight at once; {overlappingPairs} of {pairs} replace and step completion pairs ran at the same time.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  {"Shape",-22} {"calls",6} {"ok",6} {"allowed",8} {"deadlock",9} {"late key",9} {"unexpected",11}");
			foreach ((Shape shape, ShapeTally tally) in _tallies.OrderBy(entry => entry.Key))
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  {shape,-22} {tally.Calls,6} {tally.Succeeded,6} {tally.Expected,8} {tally.Deadlocks,9} {tally.LateKeys,9} {tally.Unexpected,11}");
			}

			if (_deadlockDetails.TryPeek(out string? firstDeadlock))
			{
				text.AppendLine("First deadlock:");
				text.AppendLine(firstDeadlock);
			}

			if (_lateKeyDetails.TryPeek(out string? firstLateKey))
			{
				text.AppendLine("First late key abort:");
				text.AppendLine(firstLateKey);
			}

			if (!_unexpectedDetails.IsEmpty)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"First unexpected exceptions (up to {KEPT_UNEXPECTED_DETAILS}):");
				foreach (string detail in _unexpectedDetails)
				{
					text.AppendLine(detail);
				}
			}

			return new StressReport(failures, text.ToString());
		}

		private void Classify(ShapeTally tally, Shape shape, int round, string key, Allowed allowed, Exception exception)
		{
			PostgresException? postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
			string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;

			if (string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal))
			{
				tally.Deadlock();
				_deadlockDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
			}
			else if (IsLateKey(exception, postgres, sqlState))
			{
				tally.LateKey();
				if (_lateKeyDetails.IsEmpty)
				{
					_lateKeyDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
				}
			}
			else if (IsAllowed(allowed, exception))
			{
				tally.Expect();
			}
			else
			{
				tally.Fail();
				if (_unexpectedDetails.Count < KEPT_UNEXPECTED_DETAILS)
				{
					_unexpectedDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
				}
			}
		}

		/// <summary>
		/// Tells a late-key abort from any other failure. The SQLSTATE alone does not: <c>40001</c> is also what a serialization failure
		/// raises, and that stays an unexpected exception. The text is the server's own message, without the SQLSTATE prefix
		/// the Npgsql exception adds to its <c>Message</c>.
		/// </summary>
		internal static bool IsLateKey(Exception exception, PostgresException? postgres, string? sqlState)
			=> string.Equals(sqlState, LATE_KEY_SQL_STATE, StringComparison.Ordinal)
				&& (postgres?.MessageText ?? exception.Message).StartsWith(LATE_KEY_MESSAGE_PREFIX, StringComparison.Ordinal);

		private static bool IsAllowed(Allowed allowed, Exception exception) => allowed switch
		{
			Allowed.InstanceExists => exception is WorkflowInstanceAlreadyExistsException,
			Allowed.StepMissing => exception is WorkflowStoreException { ProviderErrorCode: RAISED_EXCEPTION_SQL_STATE } store
				&& exception.GetType() == typeof(WorkflowStoreException)
				&& store.Message.StartsWith(STEP_MISSING_MESSAGE_PREFIX, StringComparison.Ordinal),
			_ => false,
		};

		private static string Describe(Shape shape, int round, string key, Exception exception, PostgresException? postgres, string? sqlState)
		{
			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"  [{shape}] round {round}, '{key}': {exception.GetType().Name} (SQLSTATE {sqlState ?? "none"}): {exception.Message}");
			if (postgres is not null)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"    Detail: {postgres.Detail}");
				text.AppendLine(CultureInfo.InvariantCulture, $"    Where: {postgres.Where}");
				text.AppendLine(CultureInfo.InvariantCulture, $"    Hint: {postgres.Hint}");
			}

			return text.ToString();
		}

		/// <summary>
		/// Measures whether the calls overlapped: the most in flight at once, and of the replace and step completion pairs
		/// on one instance, how many ran at the same time.
		/// </summary>
		private (int Peak, int Pairs, int OverlappingPairs) Overlap()
		{
			CallInterval[] intervals = [.. _intervals];

			List<(long At, int Delta)> edges = [.. intervals.SelectMany(interval => new[] { (interval.Start, 1), (interval.End, -1) })];
			edges.Sort(static (left, right) => left.At != right.At ? left.At.CompareTo(right.At) : left.Delta.CompareTo(right.Delta));
			int current = 0;
			int peak = 0;
			foreach ((long _, int delta) in edges)
			{
				current += delta;
				peak = Math.Max(peak, current);
			}

			int pairs = 0;
			int overlapping = 0;
			foreach (IGrouping<(int Round, string Key), CallInterval> group in intervals
				.Where(interval => interval.Shape is Shape.Replaces or Shape.StepCompletions)
				.GroupBy(interval => (interval.Round, interval.Key)))
			{
				CallInterval? replace = group.FirstOrDefault(interval => interval.Shape == Shape.Replaces);
				CallInterval? complete = group.FirstOrDefault(interval => interval.Shape == Shape.StepCompletions);
				if (replace is null || complete is null)
				{
					continue;
				}

				pairs++;
				if (replace.Start < complete.End && complete.Start < replace.End)
				{
					overlapping++;
				}
			}

			return (peak, pairs, overlapping);
		}
	}

	#endregion
}
