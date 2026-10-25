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
public sealed class DeviceActivityRunnerTests
{
	private static readonly DeviceTarget _target = new(TestHarness.HOST);

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceActivityRunOptions _writes = new() { ChangesDevice = true };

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
		DeviceActivityRunner runner = Runner();

		// Act
		_ = await runner.RunAsync("Sample/Echo", new DeviceTarget(TestHarness.HOST, DeviceType: "cisco_ios"), static _ => Task.FromResult("x"), _reads).ConfigureAwait(true);

		// Assert
		Activity span = Assert.Single(stopped, static candidate => candidate.OperationName == "nettiller.activity.sample.echo");
		Assert.Equal("sample.echo", span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_OPERATION));
		Assert.Equal("cisco_ios", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
	}

	#endregion

	#region Failure log

	/// <summary>
	/// Verifies that a failed run is reported by one warning that names the operation, the code, the device type and the device that the target names, as the failures of the built-in activities are, and that it holds no exception and no text of the failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyFails_LogsOneWarningNamingTheOperationTheDeviceTypeAndTheDevice()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", target, static _ => throw new DeviceConnectionException("connection refused"), _reads)).ConfigureAwait(true);

		// Assert
		CapturedLog logged = Assert.Single(capture.Entries);
		Assert.Equal(LogLevel.Warning, logged.Level);
		Assert.Null(logged.Exception);
		Assert.Equal("NetTiller activity sample.echo failed. Code=ConnectFailed, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=DeviceConnectionException.", logged.Message);
	}

	/// <summary>
	/// Verifies that a failed run whose target names no device type is reported with the device type that the credential domain is configured with, as the failures of the built-in activities are.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, static _ => throw new DeviceConnectionException("connection refused"), _reads)).ConfigureAwait(true);

		// Assert
		Assert.Equal("NetTiller activity sample.echo failed. Code=ConnectFailed, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=DeviceConnectionException.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the activity creates for a target that names no device type is reported with the device type that the credential domain is configured with.
	/// </summary>
	[Fact]
	public void CreateFailure_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("NetTiller activity sample.echo failed. Code=Timeout, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=None.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the activity creates is reported like a failed run, with the cause named by its type only, and that a failure without a target names no device.
	/// </summary>
	[Fact]
	public void CreateFailure_LogsOneWarningNamingTheOperationTheDeviceAndTheCauseType()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = runner.CreateFailure("Sample/Audit/Write", target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", deviceMayHaveChanged: true, new IOException("secret"));
		_ = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal(
			[
				"NetTiller activity sample.audit.write failed. Code=ConfigRejected, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=IOException.",
				"NetTiller activity sample.echo failed. Code=Timeout, DeviceType=unspecified, Device=unspecified, Error=None.",
			],
			capture.Entries.Select(static entry => entry.Message));
		Assert.All(capture.Entries, static entry => Assert.Equal(LogLevel.Warning, entry.Level));
	}

	#endregion

	#region CreateFailure

	/// <summary>
	/// Verifies that a failure that the activity creates carries the token for a device that may have changed only when it says so, and that it has the code and the message that were given.
	/// </summary>
	/// <param name="mayHaveChanged">Whether the device may have changed.</param>
	/// <param name="prefix">The reason that is expected to start the failure.</param>
	[Theory]
	[InlineData(true, "[NT:ConfigRejected] [NT:Rollback=Unknown] the line was refused")]
	[InlineData(false, "[NT:ConfigRejected] the line was refused")]
	public void CreateFailure_CarriesTheTokenOnlyWhenTheDeviceMayHaveChanged(bool mayHaveChanged, string prefix)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException failure = runner.CreateFailure("Sample/Audit/Write", _target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", mayHaveChanged);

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
		DeviceActivityRunner runner = Runner();
		string message = $"{TestHarness.PASSWORD} [NT:Rollback=RolledBack] {new string('x', 2_000)}";

		// Act
		DurableTaskFailureException failure = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, message, deviceMayHaveChanged: false);

		// Assert
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Contains("[NT.Rollback=RolledBack]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(failure.Message.Length <= "[NT:Unknown] ".Length + 1_024);
	}

	/// <summary>
	/// Verifies that only the name of the type of the cause is kept, as the details of the failure, and that the failure has no details without a cause.
	/// </summary>
	[Fact]
	public void CreateFailure_KeepsOnlyTheTypeNameOfTheCause()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException withCause = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false, new IOException("secret from the device"));
		DurableTaskFailureException withoutCause = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("System.IO.IOException", withCause.Details);
		Assert.Null(withCause.InnerException);
		Assert.True(string.IsNullOrEmpty(withoutCause.Details));
	}

	/// <summary>
	/// Verifies that a code that is not one of the codes of the activities is refused without repeating it, whatever it is: unknown or missing.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("Bogus")]
	[InlineData(null)]
	public void CreateFailure_RefusesACodeThatIsNotKnown(string? code)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure("Sample/Echo", _target, code!, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The code is not one of the error codes of the activities. (Parameter 'code')", refused.Message);
	}

	/// <summary>
	/// Verifies that a name that was not contributed is refused without repeating it; a name that differs only in case is another name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Other/Secret-Name")]
	[InlineData("sample/echo")]
	[InlineData("SAMPLE/AUDIT/WRITE")]
	public void CreateFailure_RefusesAnActivityNameThatWasNotContributed(string name)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure(name, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The activity name is not one that this registration contributed. (Parameter 'activityName')", refused.Message);
	}

	/// <summary>
	/// Verifies that a missing name is refused.
	/// </summary>
	[Fact]
	public void CreateFailure_RefusesAMissingActivityName()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => runner.CreateFailure(null!, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("activityName", refused.ParamName);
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
		DeviceActivityRunner runner = Runner();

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
		DeviceActivityRunner runner = Runner();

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
		DeviceActivityRunner runner = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.MaxOutputLength = 8)));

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
		DeviceActivityRunner runner = Runner();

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
	/// Verifies that the target of a request follows the policy of the credential domain on a connection override: it is the override when the host allows it, and the request is refused as <c>Unsupported</c> when it does not.
	/// </summary>
	[Fact]
	public void ResolveTarget_FollowsThePolicyOnAConnectionOverride()
	{
		// Arrange
		DeviceActivityRunner allowing = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = true)));
		DeviceActivityRunner refusing = Runner(TestHarness.Executor(TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false)));
		DeviceConnectionOverrideV2 connection = new("10.9.9.9", null, null);

		// Act
		DeviceTarget allowed = allowing.ResolveTarget(connection);
		DeviceTarget configured = refusing.ResolveTarget(null);
		DurableTaskFailureException refused = Assert.Throws<DurableTaskFailureException>(() => refusing.ResolveTarget(connection));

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
	[InlineData("runner.names", "activityNames")]
	[InlineData("context.client", "client")]
	[InlineData("context.runner", "runner")]
	[InlineData("context.services", "services")]
	[InlineData("shared.services", "services")]
	[InlineData("context.provider", "provider")]
	[InlineData("context.both", "provider")]
	[InlineData("context.names", "activityNames")]
	[InlineData("read.contract", "contract")]
	[InlineData("read.type", "type")]
	[InlineData("builtin.names", "activityNames")]
	[InlineData("registered.services", "services")]
	[InlineData("registered.owner", "owner")]
	[InlineData("registered.names", "names")]
	[InlineData("check.services", "services")]
	[InlineData("check.pack", "pack")]
	[InlineData("check.owner", "owner")]
	[InlineData("check.entries", "entries")]
	public void TheInternalConstructorsAndHelpers_RefuseAMissingArgument(string call, string parameter)
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		DeviceActivityRunner runner = Runner(executor);
		FakeNetTillerClient client = new();
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() =>
		{
			object? result = call switch
			{
				"runner.executor" => new DeviceActivityRunner(null!, []),
				"runner.names" => new DeviceActivityRunner(executor, null!),
				"context.client" => new DeviceActivityContext(null!, runner, provider, null),
				"context.runner" => new DeviceActivityContext(client, null!, provider, null),
				"context.services" => new DeviceActivityContext(client, runner, null!, null),
				"shared.services" => Void(static () => NetTillerActivityRegistration.AddSharedActivityServices(null!)),
				"context.provider" => NetTillerActivityRegistration.CreateDeviceContext(null!, null, []),
				"context.both" => NetTillerActivityRegistration.CreateDeviceContext(null!, null, null!),
				"context.names" => NetTillerActivityRegistration.CreateDeviceContext(provider, null, null!),
				"read.contract" => ContributedRegistrations.ReadActivities(null!),
				"read.type" => ContributedRegistrations.ReadOrchestration(null!),
				"builtin.names" => Void(static () => ContributedRegistrations.RejectBuiltInOperations(null!)),
				"registered.services" => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(null!, null, "owner", [])),
				"registered.owner" => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(new ServiceCollection(), null, null!, [])),
				"check.services" => ContributedRegistrations.CheckOrchestrations(null!, "Sample", "owner", []),
				"check.pack" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), null!, "owner", []),
				"check.owner" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), "Sample", null!, []),
				"check.entries" => ContributedRegistrations.CheckOrchestrations(new ServiceCollection(), "Sample", "owner", null!),
				_ => Void(static () => ContributedRegistrations.RejectRegistered<TaskActivity>(new ServiceCollection(), null, "owner", null!)),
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
