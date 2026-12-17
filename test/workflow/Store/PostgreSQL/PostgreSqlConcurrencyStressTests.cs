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
public sealed partial class PostgreSqlConcurrencyStressTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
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

	#region Measurement

	#endregion
}
