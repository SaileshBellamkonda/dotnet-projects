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
public sealed partial class DeviceStepRunnerTests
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
}
