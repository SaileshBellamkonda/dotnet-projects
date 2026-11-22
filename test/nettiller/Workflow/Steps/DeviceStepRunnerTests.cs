// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests the runner that a package gets for the steps it contributes: that it runs a body the way the built-in steps run theirs, and what it refuses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceStepRunnerTests
{
	private static readonly DeviceTarget _target = new(TestHarness.HOST);

	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceStepRunOptions _writes = new() { ChangesDevice = true };

	private static DeviceStepRunner Runner(NetTillerStepExecutor? executor = null)
		=> new(executor ?? TestHarness.Executor(), ["Sample/Echo", "Sample/Audit/Write"]);

	#region RunAsync

	/// <summary>
	/// Verifies that the result of the body is returned, and that the body is given a token that the deadline can cancel.
	/// </summary>
	[Fact]
	public async Task RunAsync_ReturnsTheResultOfTheBodyWithATokenThatTheDeadlineCancels()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		CancellationToken seen = CancellationToken.None;

		// Act
		string result = await runner.RunAsync("Sample/Echo", _target, token =>
		{
			seen = token;
			return Task.FromResult("done");
		}, _reads, CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal("done", result);
		Assert.True(seen.CanBeCanceled);
	}

	/// <summary>
	/// Verifies that a name that the registration did not contribute is refused before the body runs, and that the text of the exception does not repeat the name; a name that differs only in case is another name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Other/Secret-Name")]
	[InlineData("sample/echo")]
	[InlineData("SAMPLE/AUDIT/WRITE")]
	public void RunAsync_WithANameThatWasNotContributed_ThrowsBeforeTheBodyRuns(string name)
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		bool ran = false;

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() =>
		{
			_ = runner.RunAsync(name, _target, _ =>
			{
				ran = true;
				return Task.FromResult("x");
			}, _reads, CancellationToken.None);
		});

		// Assert
		Assert.Equal("stepName", refused.ParamName);
		Assert.Equal("The step name is not one that this registration contributed. (Parameter 'stepName')", refused.Message);
		Assert.False(ran);
	}

	/// <summary>
	/// Verifies that each argument is checked first, before the name is looked up and before the timeout is judged: a missing target is reported as missing although the name is unknown or the timeout is zero.
	/// </summary>
	/// <param name="argument">What is missing.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("stepName", "stepName")]
	[InlineData("target", "target")]
	[InlineData("body", "body")]
	[InlineData("options", "options")]
	[InlineData("target.unknownName", "target")]
	[InlineData("target.timeout", "target")]
	public void RunAsync_WithANullArgument_Throws(string argument, string parameter)
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		Func<CancellationToken, Task<string>> body = static _ => Task.FromResult("x");

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			_ = argument switch
			{
				"stepName" => runner.RunAsync(null!, _target, body, _reads, CancellationToken.None),
				"target" => runner.RunAsync("Sample/Echo", null!, body, _reads, CancellationToken.None),
				"target.unknownName" => runner.RunAsync("Other/Name", null!, body, _reads, CancellationToken.None),
				"target.timeout" => runner.RunAsync("Sample/Echo", null!, body, new DeviceStepRunOptions { ChangesDevice = false, Timeout = TimeSpan.Zero }, CancellationToken.None),
				"body" => runner.RunAsync<string>("Sample/Echo", _target, null!, _reads, CancellationToken.None),
				_ => runner.RunAsync("Sample/Echo", _target, body, null!, CancellationToken.None),
			};
		});

		// Assert
		Assert.Equal(parameter, thrown.ParamName);
	}

	/// <summary>
	/// Verifies that an exception of the body is raised as a failure with a <c>[NT:Code]</c> reason that holds no secret of the credential domain and no inner exception, so that nothing of what the device printed reaches the history.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyThrows_RaisesAScrubbedFailureWithoutTheCause()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		InvalidOperationException cause = new($"the device printed {TestHarness.PASSWORD}");

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw cause, _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unknown]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code));
		Assert.Equal("Unknown", code);
	}

	/// <summary>
	/// Verifies that a failure of a step that changes the device carries the token that says that the device may not be in the state it was in before: the rule comes from the options of the run, because the operation
	/// of a contributed step is not in the catalog of the built-in ones.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAStepThatChangesTheDeviceFails_CarriesTheTokenForADeviceThatMayHaveChanged()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		StepFailureException wrote = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, static _ => throw new InvalidOperationException("boom"), _writes, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unknown] [NT:Rollback=Unknown] ", wrote.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(wrote));
	}

	/// <summary>
	/// Verifies that a failure of a step that only reads carries no token.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAStepThatReadsFails_CarriesNoToken()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		StepFailureException read = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, static _ => throw new InvalidOperationException("boom"), _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain("Rollback", read.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(read));
	}

	/// <summary>
	/// Verifies that a failure that says that it left the device untouched (a request that was refused) carries no token even for a step that changes the device.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheFailureLeftTheDeviceUntouched_CarriesNoTokenForAStepThatChangesTheDevice()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, static _ => throw new NetTillerRequestException("refused"), _writes, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] refused", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	/// <summary>
	/// Verifies that a failure that says that the device still holds part of what was sent (a line was rejected after others were accepted) carries the token for a step that changes the device, the same reason that the built-in step that sends
	/// configuration raises for it, and no token for a step that only reads.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheFailureSaysThatTheDeviceHoldsPartOfTheChange_CarriesTheTokenForAStepThatChangesTheDevice()
	{
		// Arrange
		static Exception Cause() => new DeviceConfigException("line 3 was rejected") { RetainedLineCount = 2 };
		NetTillerStepExecutor executor = TestHarness.Executor();
		DeviceStepRunner runner = Runner(executor);

		// Act
		StepFailureException builtIn = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(NetTillerOperations.CONFIG_SEND, null, _ => throw Cause(), CancellationToken.None)).ConfigureAwait(true);
		StepFailureException wrote = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, _ => throw Cause(), _writes, CancellationToken.None)).ConfigureAwait(true);
		StepFailureException read = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw Cause(), _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] [NT:Rollback=Unknown] ", wrote.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(wrote));
		Assert.Equal(builtIn.Message, wrote.Message);
		Assert.StartsWith("[NT:ConfigRejected] ", read.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("[NT:Rollback=", read.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(read));
	}

	/// <summary>
	/// Verifies that a failure that the body raises itself passes through unchanged.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyRaisesAFailure_PassesItThrough()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		StepFailureException own = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "own text");

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw own, _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.Same(own, failure);
	}

	#endregion

	#region Engine cancellation

	/// <summary>
	/// Verifies that the token of the engine (a lost lease or a worker shutdown) stops the body and reaches the engine as an <see cref="OperationCanceledException"/> that carries that token, and not as a failure with a <c>[NT:Code]</c> reason:
	/// a step that the engine cancelled is delivered again, and must not be recorded as failed.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheEngineCancels_RaisesTheCancellationWithTheTokenOfTheEngine()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		using CancellationTokenSource engine = new();
		CancellationToken seen = CancellationToken.None;

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, async token =>
		{
			seen = token;
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, _reads, engine.Token);
		await engine.CancelAsync().ConfigureAwait(true);
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(engine.Token, canceled.CancellationToken);
		Assert.True(seen.IsCancellationRequested);
	}

	#endregion

	#region Deadline

	/// <summary>
	/// Verifies that the deadline of the run is the timeout of the options and that the step timeout of the credential domain is the deadline when the run names none: the body is cancelled at the deadline and the failure is <c>Timeout</c>.
	/// </summary>
	/// <param name="runSeconds">The timeout of the run in seconds, or zero for none.</param>
	/// <param name="domainSeconds">The step timeout of the credential domain in seconds.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(30, 300)]
	[InlineData(0, 10)]
	public async Task RunAsync_CutsTheBodyOffAtTheDeadline(int runSeconds, int domainSeconds)
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.StepTimeout = TimeSpan.FromSeconds(domainSeconds)), timeProvider: time));
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = runSeconds == 0 ? null : TimeSpan.FromSeconds(runSeconds) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(runSeconds == 0 ? domainSeconds : runSeconds));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a body that ignores its token is abandoned once the deadline and the time that Core needs to close a connection have passed, and that the failure is <c>Timeout</c>, so that a hung body cannot hold the step.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyIgnoresItsToken_AbandonsItAfterTheDeadlineAndTheCloseTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerOptions core = TestHarness.CoreOptions(static o => o.SessionCloseTimeout = TimeSpan.FromSeconds(5));
		DeviceStepRunner runner = Runner(TestHarness.Executor(coreOptions: core, timeProvider: time));
		TaskCompletionSource<string> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, _ => never.Task, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(30));
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(5));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a deadline that elapses during a step that may have sent a commit is reported as <c>CommitOutcomeUnknown</c> with the token for a device that may have changed.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheDeadlineElapsesDuringACommit_ReportsCommitOutcomeUnknown()
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(timeProvider: time));
		DeviceStepRunOptions options = new() { ChangesDevice = true, CommitRequested = true, Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Audit/Write", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(30));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a timeout of a run that is zero, negative or longer than 24 hours is refused.
	/// </summary>
	/// <param name="milliseconds">The timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1_000)]
	[InlineData(86_400_001)]
	public void RunAsync_RefusesATimeoutOutsideItsBounds(int milliseconds)
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		ArgumentOutOfRangeException refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options, CancellationToken.None); });

		// Assert
		Assert.Equal("options", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a timeout of 24 hours, the longest, is accepted.
	/// </summary>
	[Fact]
	public async Task RunAsync_AcceptsATimeoutOfTwentyFourHours()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		DeviceStepRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromHours(24) };

		// Act
		string result = await runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options, CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal("x", result);
	}

	#endregion

	#region Parity with the built-in steps

	/// <summary>
	/// Verifies that the runner raises the same failure as the executor that runs the built-in steps, for the same exception: the same reason and the same type of the cause, for an operation that only reads and for one that changes the device.
	/// </summary>
	/// <param name="kind">The exception that the body throws.</param>
	[Theory]
	[InlineData("connection")]
	[InlineData("timeout-exception")]
	[InlineData("invalid-operation")]
	[InlineData("request")]
	[InlineData("lines-retained")]
	public async Task RunAsync_RaisesTheFailureThatTheExecutorRaisesForTheBuiltInSteps(string kind)
	{
		// Arrange
		static Exception Cause(string kind) => kind switch
		{
			"connection" => new DeviceConnectionException($"connection refused by {TestHarness.HOST} {TestHarness.PASSWORD}"),
			"timeout-exception" => new TimeoutException("the device did not answer"),
			"request" => new NetTillerRequestException("the request names another host"),
			"lines-retained" => new DeviceConfigException("line 3 was rejected") { RetainedLineCount = 2 },
			_ => new InvalidOperationException("boom"),
		};
		NetTillerStepExecutor executor = TestHarness.Executor();
		DeviceStepRunner runner = Runner(executor);

		// Act
		StepFailureException builtInRead = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(NetTillerOperations.COMMAND_SEND, null, _ => throw Cause(kind), CancellationToken.None)).ConfigureAwait(true);
		StepFailureException builtInWrite = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(NetTillerOperations.CONFIG_SEND, null, _ => throw Cause(kind), CancellationToken.None)).ConfigureAwait(true);
		StepFailureException contributedRead = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw Cause(kind), _reads, CancellationToken.None)).ConfigureAwait(true);
		StepFailureException contributedWrite = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, _ => throw Cause(kind), _writes, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.Equal(builtInRead.Message, contributedRead.Message);
		Assert.Equal(builtInRead.FailureDetails?.ErrorType, contributedRead.FailureDetails?.ErrorType);
		Assert.Equal(builtInWrite.Message, contributedWrite.Message);
		Assert.Equal(builtInWrite.FailureDetails?.ErrorType, contributedWrite.FailureDetails?.ErrorType);
	}

	/// <summary>
	/// Verifies that the runner raises the same timeout as the executor does for the built-in steps, at the same deadline, for an operation that only reads and for one that sent a commit.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_RaisesTheTimeoutThatTheExecutorRaisesForTheBuiltInSteps()
	{
		// Arrange
		static async Task<string> Hang(CancellationToken token)
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}

		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(TestHarness.StepOptions(o => o.StepTimeout = TimeSpan.FromSeconds(20)), timeProvider: time);
		DeviceStepRunner runner = Runner(executor);

		// Act
		Task<string> builtInRead = executor.RunAsync(NetTillerOperations.COMMAND_SEND, null, Hang, CancellationToken.None);
		Task<string> builtInCommit = executor.RunAsync(NetTillerOperations.CONFIG_COMMIT, null, Hang, CancellationToken.None, commitRequested: true);
		Task<string> contributedRead = runner.RunAsync("Sample/Echo", _target, Hang, _reads, CancellationToken.None);
		Task<string> contributedCommit = runner.RunAsync("Sample/Audit/Write", _target, Hang, new DeviceStepRunOptions { ChangesDevice = true, CommitRequested = true }, CancellationToken.None);
		time.Advance(TimeSpan.FromSeconds(20));
		StepFailureException read = await Assert.ThrowsAsync<StepFailureException>(() => builtInRead.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException commit = await Assert.ThrowsAsync<StepFailureException>(() => builtInCommit.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException contributedReadFailure = await Assert.ThrowsAsync<StepFailureException>(() => contributedRead.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException contributedCommitFailure = await Assert.ThrowsAsync<StepFailureException>(() => contributedCommit.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(read.Message, contributedReadFailure.Message);
		Assert.Equal(commit.Message, contributedCommitFailure.Message);
		Assert.StartsWith("[NT:Timeout] The step exceeded its timeout of 00:00:20.", contributedReadFailure.Message, StringComparison.Ordinal);
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] ", contributedCommitFailure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Telemetry

	/// <summary>
	/// Verifies that a run is metered under the operation that the name derives, in lower case with each slash written as a dot, and not under the name itself.
	/// </summary>
	[Fact]
	public async Task RunAsync_MetersTheRunUnderTheOperationOfTheName()
	{
		// Arrange
		using TestMeterFactory meters = new();
		NetTillerStepTelemetry telemetry = new(meters);
		DeviceStepRunner runner = Runner(TestHarness.Executor(telemetry: telemetry));
		ConcurrentBag<(string Instrument, string? Operation)> seen = [];
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, source) =>
		{
			if (meters.Meters.Contains(instrument.Meter))
			{
				source.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => seen.Add((instrument.Name, tags.ToArray().Where(static tag => tag.Key == "operation").Select(static tag => tag.Value?.ToString()).SingleOrDefault())));
		listener.Start();

		// Act
		_ = await runner.RunAsync("Sample/Audit/Write", _target, static _ => Task.FromResult("x"), _writes, CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Contains(("step.nettiller.sample.audit.write.runs", "sample.audit.write"), seen);
	}

	/// <summary>
	/// Verifies that a run is traced under a span of the operation that the name derives, and that the span names the operation.
	/// </summary>
	[Fact]
	public async Task RunAsync_TracesTheRunUnderTheOperationOfTheName()
	{
		// Arrange
		ConcurrentBag<Activity> stopped = [];
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = stopped.Add,
		};
		ActivitySource.AddActivityListener(listener);
		DeviceStepRunner runner = Runner();

		// Act
		_ = await runner.RunAsync("Sample/Echo", new DeviceTarget(TestHarness.HOST, DeviceType: "cisco_ios"), static _ => Task.FromResult("x"), _reads, CancellationToken.None).ConfigureAwait(true);

		// Assert
		Activity span = Assert.Single(stopped, static candidate => candidate.OperationName == "nettiller.step.sample.echo");
		Assert.Equal("sample.echo", span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_OPERATION));
		Assert.Equal("cisco_ios", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
	}

	#endregion

	#region Failure log

	/// <summary>
	/// Verifies that a failed run is reported by one warning that names the operation, the code, the device type and the device that the target names, as the failures of the built-in steps are, and that it holds no exception and no text of the failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyFails_LogsOneWarningNamingTheOperationTheDeviceTypeAndTheDevice()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", target, static _ => throw new DeviceConnectionException("connection refused"), _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		CapturedLog logged = Assert.Single(capture.Entries);
		Assert.Equal(LogLevel.Warning, logged.Level);
		Assert.Null(logged.Exception);
		Assert.Equal("NetTiller step sample.echo failed. Code=ConnectFailed, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=DeviceConnectionException.", logged.Message);
	}

	/// <summary>
	/// Verifies that a failed run whose target names no device type is reported with the device type that the credential domain is configured with, as the failures of the built-in steps are.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, static _ => throw new DeviceConnectionException("connection refused"), _reads, CancellationToken.None)).ConfigureAwait(true);

		// Assert
		Assert.Equal("NetTiller step sample.echo failed. Code=ConnectFailed, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=DeviceConnectionException.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the step creates for a target that names no device type is reported with the device type that the credential domain is configured with.
	/// </summary>
	[Fact]
	public void CreateFailure_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("NetTiller step sample.echo failed. Code=Timeout, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=None.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the step creates is reported like a failed run, with the cause named by its type only, and that a failure without a target names no device.
	/// </summary>
	[Fact]
	public void CreateFailure_LogsOneWarningNamingTheOperationTheDeviceAndTheCauseType()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceStepRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = runner.CreateFailure("Sample/Audit/Write", target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", deviceMayHaveChanged: true, new IOException("secret"));
		_ = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal(
			[
				"NetTiller step sample.audit.write failed. Code=ConfigRejected, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=IOException.",
				"NetTiller step sample.echo failed. Code=Timeout, DeviceType=unspecified, Device=unspecified, Error=None.",
			],
			capture.Entries.Select(static entry => entry.Message));
		Assert.All(capture.Entries, static entry => Assert.Equal(LogLevel.Warning, entry.Level));
	}

	#endregion

	#region CreateFailure

	/// <summary>
	/// Verifies that a failure that the step creates carries the token for a device that may have changed only when it says so, and that it has the code and the message that were given.
	/// </summary>
	/// <param name="mayHaveChanged">Whether the device may have changed.</param>
	/// <param name="prefix">The reason that is expected to start the failure.</param>
	[Theory]
	[InlineData(true, "[NT:ConfigRejected] [NT:Rollback=Unknown] the line was refused")]
	[InlineData(false, "[NT:ConfigRejected] the line was refused")]
	public void CreateFailure_CarriesTheTokenOnlyWhenTheDeviceMayHaveChanged(bool mayHaveChanged, string prefix)
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		StepFailureException failure = runner.CreateFailure("Sample/Audit/Write", _target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", mayHaveChanged);

		// Assert
		Assert.Equal(prefix, failure.Message);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the message of a failure is scrubbed and bounded, and that a token in it cannot pass for the token of the reason.
	/// </summary>
	[Fact]
	public void CreateFailure_ScrubsAndBoundsTheMessage()
	{
		// Arrange
		DeviceStepRunner runner = Runner();
		string message = $"{TestHarness.PASSWORD} [NT:Rollback=RolledBack] {new string('x', 2_000)}";

		// Act
		StepFailureException failure = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, message, deviceMayHaveChanged: false);

		// Assert
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Contains("[NT.Rollback=RolledBack]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(failure.Message.Length <= "[NT:Unknown] ".Length + 1_024);
	}

	/// <summary>
	/// Verifies that only the name of the type of the cause is kept, as the error type of the details of the failure, and that the failure names its own type without a cause.
	/// </summary>
	[Fact]
	public void CreateFailure_KeepsOnlyTheTypeNameOfTheCause()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		StepFailureException withCause = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false, new IOException("secret from the device"));
		StepFailureException withoutCause = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("System.IO.IOException", withCause.FailureDetails?.ErrorType);
		Assert.Null(withCause.InnerException);
		Assert.Equal("GoldBull.NetTiller.Workflow.NetTillerFailure", withoutCause.FailureDetails?.ErrorType);
	}

	/// <summary>
	/// Verifies that a code that is not one of the codes of the steps is refused without repeating it, whatever it is: unknown or missing.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("Bogus")]
	[InlineData(null)]
	public void CreateFailure_RefusesACodeThatIsNotKnown(string? code)
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure("Sample/Echo", _target, code!, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The code is not one of the error codes of the steps. (Parameter 'code')", refused.Message);
	}

	/// <summary>
	/// Verifies that a name that was not contributed is refused without repeating it; a name that differs only in case is another name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Other/Secret-Name")]
	[InlineData("sample/echo")]
	[InlineData("SAMPLE/AUDIT/WRITE")]
	public void CreateFailure_RefusesAStepNameThatWasNotContributed(string name)
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure(name, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The step name is not one that this registration contributed. (Parameter 'stepName')", refused.Message);
	}

	/// <summary>
	/// Verifies that a missing name is refused.
	/// </summary>
	[Fact]
	public void CreateFailure_RefusesAMissingStepName()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => runner.CreateFailure(null!, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("stepName", refused.ParamName);
	}

	#endregion

	#region Text and target

	/// <summary>
	/// Verifies that the scrubber removes the secrets of the credential domain, and passes null through.
	/// </summary>
	[Fact]
	public void Scrub_RemovesTheSecretsOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		string? scrubbed = runner.Scrub($"password {TestHarness.PASSWORD} enable {TestHarness.ENABLE_SECRET}");
		string? none = runner.Scrub(null);

		// Assert
		Assert.NotNull(scrubbed);
		Assert.DoesNotContain(TestHarness.PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.ENABLE_SECRET, scrubbed, StringComparison.Ordinal);
		Assert.StartsWith("password ", scrubbed, StringComparison.Ordinal);
		Assert.Null(none);
	}

	/// <summary>
	/// Verifies that a safe message is one line of printable text without the secrets, with a token of the failure format rewritten, cut at 1,024 characters.
	/// </summary>
	[Fact]
	public void SafeMessage_ReturnsOneScrubbedBoundedLine()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		string line = runner.SafeMessage($"first\nsecond [NT:Timeout] {TestHarness.PASSWORD}");
		string bounded = runner.SafeMessage(new string('y', 5_000));

		// Assert
		Assert.StartsWith("first second [NT.Timeout] ", line, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, line, StringComparison.Ordinal);
		Assert.Equal(1_024, bounded.Length);
	}

	/// <summary>
	/// Verifies that a returned output is cut at the output limit of the credential domain, and that a text within the limit and a missing text are not reported as cut.
	/// </summary>
	[Fact]
	public void BoundOutput_CutsAtTheLimitOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.MaxOutputLength = 8)));

		// Act
		(string? cut, bool wasCut) = runner.BoundOutput("0123456789");
		(string? whole, bool wholeWasCut) = runner.BoundOutput("01234567");
		(string? none, bool noneWasCut) = runner.BoundOutput(null);

		// Assert
		Assert.Equal("01234567", cut);
		Assert.True(wasCut);
		Assert.Equal("01234567", whole);
		Assert.False(wholeWasCut);
		Assert.Null(none);
		Assert.False(noneWasCut);
	}

	/// <summary>
	/// Verifies that a returned output is scrubbed of the secrets of the credential domain before it is cut, with a limit that is longer than the secret.
	/// </summary>
	[Fact]
	public void BoundOutput_ScrubsTheSecretsOfTheDomain()
	{
		// Arrange
		DeviceStepRunner runner = Runner();

		// Act
		(string? scrubbed, bool wasCut) = runner.BoundOutput($"login {TestHarness.PASSWORD} accepted");

		// Assert
		Assert.NotNull(scrubbed);
		Assert.DoesNotContain(TestHarness.PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.StartsWith("login ", scrubbed, StringComparison.Ordinal);
		Assert.EndsWith(" accepted", scrubbed, StringComparison.Ordinal);
		Assert.False(wasCut);
	}

	/// <summary>
	/// Verifies that the secrets are removed before the output is cut, and not after: with a limit that falls inside the secret, no part of it may be left, because a cut secret is no longer one that the scrubber can find.
	/// </summary>
	[Fact]
	public void BoundOutput_WhenTheLimitFallsInsideASecret_LeavesNoPartOfIt()
	{
		// Arrange
		DeviceStepRunner runner = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.MaxOutputLength = 9)));

		// Act
		(string? bound, bool wasCut) = runner.BoundOutput($"login {TestHarness.PASSWORD} accepted");

		// Assert
		Assert.DoesNotContain("Sup", bound, StringComparison.Ordinal);
		Assert.Equal("login ***", bound);
		Assert.True(wasCut);
	}

	/// <summary>
	/// Verifies that the target of a request follows the policy of the credential domain on a connection override: it is the override when the host allows it, and the request is refused as <c>Unsupported</c> when it does not.
	/// </summary>
	[Fact]
	public void ResolveTarget_FollowsThePolicyOnAConnectionOverride()
	{
		// Arrange
		DeviceStepRunner allowing = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = true)));
		DeviceStepRunner refusing = Runner(TestHarness.Executor(TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false)));
		DeviceConnectionOverrideV2 connection = new("10.9.9.9", null, null);

		// Act
		DeviceTarget allowed = allowing.ResolveTarget(connection);
		DeviceTarget configured = refusing.ResolveTarget(null);
		StepFailureException refused = Assert.Throws<StepFailureException>(() => refusing.ResolveTarget(connection));

		// Assert
		Assert.Equal("10.9.9.9", allowed.Host);
		Assert.Equal(TestHarness.HOST, configured.Host);
		Assert.StartsWith("[NT:Unsupported]", refused.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Construction

	/// <summary>
	/// Verifies that the runner, the context and the registration helpers refuse a missing argument, and name it.
	/// </summary>
	/// <param name="call">The call that gets the missing argument.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("runner.executor", "executor")]
	[InlineData("runner.names", "stepNames")]
	[InlineData("context.client", "client")]
	[InlineData("context.runner", "runner")]
	[InlineData("context.services", "services")]
	[InlineData("context.provider", "provider")]
	[InlineData("context.both", "provider")]
	[InlineData("context.names", "stepNames")]
	[InlineData("builtin.names", "stepNames")]
	[InlineData("read.type", "type")]
	[InlineData("check.services", "services")]
	[InlineData("check.scope", "scope")]
	[InlineData("check.pack", "pack")]
	[InlineData("check.owner", "owner")]
	[InlineData("check.entries", "entries")]
	public void TheInternalConstructorsAndHelpers_RefuseAMissingArgument(string call, string parameter)
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		DeviceStepRunner runner = Runner(executor);
		FakeNetTillerClient client = new();
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			object? result = call switch
			{
				"runner.executor" => new DeviceStepRunner(null!, []),
				"runner.names" => new DeviceStepRunner(executor, null!),
				"context.client" => new DeviceStepContext(null!, runner, provider, null),
				"context.runner" => new DeviceStepContext(client, null!, provider, null),
				"context.services" => new DeviceStepContext(client, runner, null!, null),
				"context.provider" => NetTillerStepRegistration.CreateDeviceContext(null!, null, []),
				"context.both" => NetTillerStepRegistration.CreateDeviceContext(null!, null, null!),
				"context.names" => NetTillerStepRegistration.CreateDeviceContext(provider, null, null!),
				"builtin.names" => Void(static () => ContributedRegistrations.RejectBuiltInOperations(null!)),
				"read.type" => ContributedRegistrations.ReadWorkflow(null!),
				"check.services" => ContributedRegistrations.CheckWorkflows(null!, builder, "Sample", "owner", []),
				"check.scope" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), null!, "Sample", "owner", []),
				"check.pack" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, null!, "owner", []),
				"check.owner" => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, "Sample", null!, []),
				_ => ContributedRegistrations.CheckWorkflows(new ServiceCollection(), builder, "Sample", "owner", null!),
			};
			GC.KeepAlive(result);
		});

		// Assert
		Assert.Equal(parameter, thrown.ParamName);
	}

	private static object? Void(Action action)
	{
		action();
		return null;
	}

	#endregion
}
