// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests the runner that a package gets for the activities it contributes: that it runs a body the way the built-in activities run theirs, and what it refuses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceActivityRunnerTests
{
	private static readonly DeviceTarget _target = new(TestHarness.HOST);

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceActivityRunOptions _writes = new() { ChangesDevice = true };

	private const string TEST_SOURCE_NAME = "GoldBull.Test.DeviceActivityRunner";

	private static readonly ActivitySource _testSource = new(TEST_SOURCE_NAME);

	private static DeviceActivityRunner Runner(NetTillerActivityExecutor? executor = null)
		=> new(executor ?? TestHarness.Executor(), ["Sample/Echo", "Sample/Audit/Write"]);

	#region RunAsync

	/// <summary>
	/// Verifies that the result of the body is returned, and that the body is given a token that the deadline can cancel.
	/// </summary>
	[Fact]
	public async Task RunAsync_ReturnsTheResultOfTheBodyWithATokenThatTheDeadlineCancels()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();
		CancellationToken seen = CancellationToken.None;

		// Act
		string result = await runner.RunAsync("Sample/Echo", _target, token =>
		{
			seen = token;
			return Task.FromResult("done");
		}, _reads).ConfigureAwait(true);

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
		DeviceActivityRunner runner = Runner();
		bool ran = false;

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() =>
		{
			_ = runner.RunAsync(name, _target, _ =>
			{
				ran = true;
				return Task.FromResult("x");
			}, _reads);
		});

		// Assert
		Assert.Equal("activityName", refused.ParamName);
		Assert.Equal("The activity name is not one that this registration contributed. (Parameter 'activityName')", refused.Message);
		Assert.False(ran);
	}

	/// <summary>
	/// Verifies that each argument is checked first, before the name is looked up and before the timeout is judged: a missing target is reported as missing although the name is unknown or the timeout is zero.
	/// </summary>
	/// <param name="argument">What is missing.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("activityName", "activityName")]
	[InlineData("target", "target")]
	[InlineData("body", "body")]
	[InlineData("options", "options")]
	[InlineData("target.unknownName", "target")]
	[InlineData("target.timeout", "target")]
	public void RunAsync_WithANullArgument_Throws(string argument, string parameter)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();
		Func<CancellationToken, Task<string>> body = static _ => Task.FromResult("x");

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			_ = argument switch
			{
				"activityName" => runner.RunAsync(null!, _target, body, _reads),
				"target" => runner.RunAsync("Sample/Echo", null!, body, _reads),
				"target.unknownName" => runner.RunAsync("Other/Name", null!, body, _reads),
				"target.timeout" => runner.RunAsync("Sample/Echo", null!, body, new DeviceActivityRunOptions { ChangesDevice = false, Timeout = TimeSpan.Zero }),
				"body" => runner.RunAsync<string>("Sample/Echo", _target, null!, _reads),
				_ => runner.RunAsync("Sample/Echo", _target, body, null!),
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
		DeviceActivityRunner runner = Runner();
		InvalidOperationException cause = new($"the device printed {TestHarness.PASSWORD}");

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw cause, _reads)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unknown]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code));
		Assert.Equal("Unknown", code);
	}

	/// <summary>
	/// Verifies that a failure of an activity that changes the device carries the token that says that the device may not be in the state it was in before: the rule comes from the options of the run, because the operation
	/// of a contributed activity is not in the catalog of the built-in ones.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAnActivityThatChangesTheDeviceFails_CarriesTheTokenForADeviceThatMayHaveChanged()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException wrote = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, static _ => throw new InvalidOperationException("boom"), _writes)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unknown] [NT:Rollback=Unknown] ", wrote.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(wrote));
	}

	/// <summary>
	/// Verifies that a failure of an activity that only reads carries no token.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAnActivityThatReadsFails_CarriesNoToken()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException read = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, static _ => throw new InvalidOperationException("boom"), _reads)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain("Rollback", read.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(read));
	}

	/// <summary>
	/// Verifies that a failure that says that it left the device untouched (a request that was refused) carries no token even for an activity that changes the device.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheFailureLeftTheDeviceUntouched_CarriesNoTokenForAnActivityThatChangesTheDevice()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Audit/Write", _target, static _ => throw new NetTillerRequestException("refused"), _writes)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] refused", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	/// <summary>
	/// Verifies that a failure that the body raises itself passes through unchanged.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyRaisesAFailure_PassesItThrough()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();
		DurableTaskFailureException own = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "own text");

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, _ => throw own, _writes)).ConfigureAwait(true);

		// Assert
		Assert.Same(own, failure);
	}

	#endregion

	#region Deadline

	/// <summary>
	/// Verifies that the deadline of the run is the timeout of the options and that the activity timeout of the credential domain is the deadline when the run names none: the body is cancelled at the deadline and the failure is <c>Timeout</c>.
	/// </summary>
	/// <param name="runSeconds">The timeout of the run in seconds, or zero for none.</param>
	/// <param name="domainSeconds">The activity timeout of the credential domain in seconds.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(30, 300)]
	[InlineData(0, 10)]
	public async Task RunAsync_CutsTheBodyOffAtTheDeadline(int runSeconds, int domainSeconds)
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.ActivityTimeout = TimeSpan.FromSeconds(domainSeconds)), timeProvider: time));
		DeviceActivityRunOptions options = new() { ChangesDevice = false, Timeout = runSeconds == 0 ? null : TimeSpan.FromSeconds(runSeconds) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Echo", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options);
		time.Advance(TimeSpan.FromSeconds(runSeconds == 0 ? domainSeconds : runSeconds));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a deadline that elapses during an activity that may have sent a commit is reported as <c>CommitOutcomeUnknown</c> with the token for a device that may have changed.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheDeadlineElapsesDuringACommit_ReportsCommitOutcomeUnknown()
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(timeProvider: time));
		DeviceActivityRunOptions options = new() { ChangesDevice = true, CommitRequested = true, Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Task<string> running = runner.RunAsync("Sample/Audit/Write", _target, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return "never";
		}, options);
		time.Advance(TimeSpan.FromSeconds(30));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
		DeviceActivityRunner runner = Runner();
		DeviceActivityRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		ArgumentOutOfRangeException refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options); });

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
		DeviceActivityRunner runner = Runner();
		DeviceActivityRunOptions options = new() { ChangesDevice = false, Timeout = TimeSpan.FromHours(24) };

		// Act
		string result = await runner.RunAsync("Sample/Echo", _target, static _ => Task.FromResult("x"), options).ConfigureAwait(true);

		// Assert
		Assert.Equal("x", result);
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
		NetTillerActivityTelemetry telemetry = new(meters);
		DeviceActivityRunner runner = Runner(TestHarness.Executor(telemetry: telemetry));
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
		_ = await runner.RunAsync("Sample/Audit/Write", _target, static _ => Task.FromResult("x"), _writes).ConfigureAwait(true);

		// Assert
		Assert.Contains(("activity.nettiller.sample.audit.write.runs", "sample.audit.write"), seen);
	}

	/// <summary>
	/// Verifies that a run is traced under a span of the operation that the name derives, and that the span names the operation.
	/// </summary>
	/// <remarks>
	/// An <see cref="ActivityListener"/> is process-wide and the test classes run in parallel, so the test starts a parent span of its own and looks only at the spans of that trace.
	/// </remarks>
	[Fact]
	public async Task RunAsync_TracesTheRunUnderTheOperationOfTheName()
	{
		// Arrange
		ConcurrentBag<Activity> stopped = [];
		using ActivityListener listener = Listen(stopped);
		DeviceActivityRunner runner = Runner();
		using Activity parent = StartParent();

		// Act
		_ = await runner.RunAsync("Sample/Echo", new DeviceTarget(TestHarness.HOST, DeviceType: "cisco_ios"), static _ => Task.FromResult("x"), _reads).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(stopped, parent), static candidate => candidate.OperationName == "nettiller.activity.sample.echo");
		Assert.Equal("sample.echo", span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_OPERATION));
		Assert.Equal("cisco_ios", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that the span of a run is told from the span of another run of the same activity that is traced on the same source at the same time, as a run of another test class is: the other run
	/// has a trace of its own and is not the span of this run.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAnotherRunOfTheSameNameIsTraced_ReportsOnlyTheSpanOfItsOwnTrace()
	{
		// Arrange
		ConcurrentBag<Activity> stopped = [];
		using ActivityListener listener = Listen(stopped);
		DeviceActivityRunner runner = Runner();
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");
		using Activity other = StartParent();
		_ = await runner.RunAsync("Sample/Echo", target, static _ => Task.FromResult("competing"), _reads).ConfigureAwait(true);
		other.Stop();
		using Activity parent = StartParent();

		// Act
		_ = await runner.RunAsync("Sample/Echo", target, static _ => Task.FromResult("x"), _reads).ConfigureAwait(true);

		// Assert
		parent.Stop();
		_ = Assert.Single(SpansOf(stopped, other), static candidate => candidate.OperationName == "nettiller.activity.sample.echo");
		Activity span = Assert.Single(SpansOf(stopped, parent), static candidate => candidate.OperationName == "nettiller.activity.sample.echo");
		Assert.Equal(parent.SpanId, span.ParentSpanId);
	}

	private static ActivityListener Listen(ConcurrentBag<Activity> stopped)
	{
		ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name is NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME or TEST_SOURCE_NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = stopped.Add,
		};
		ActivitySource.AddActivityListener(listener);
		return listener;
	}

	// Each parent is the root of its own trace. One that is started while another activity is current joins that trace, and the spans of the two cannot be told apart.
	private static Activity StartParent()
	{
		Activity.Current = null;
		return _testSource.StartActivity("activity:Test") ?? throw new InvalidOperationException("The test listener did not sample the parent span.");
	}

	private static Activity[] SpansOf(ConcurrentBag<Activity> stopped, Activity parent) => [.. stopped.Where(span => span.TraceId == parent.TraceId && span.Source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME)];

	#endregion
}
