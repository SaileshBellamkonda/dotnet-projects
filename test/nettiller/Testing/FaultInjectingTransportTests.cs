// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the fault-injection decorator, one for each fault, through the surface that a consumer uses: a host built in a container with the in-memory device as the session protocol, the faults put in with <c>AddFaultInjection</c>, the lab platform of the consumer samples, and a
/// manual clock. Each test asserts the reaction of the engine that <c>docs/guide/nettiller/index.md</c> documents for the situation the fault stands for, and the statement it asserts is quoted in the summary of the test. The device itself is never changed: every fault is applied to the
/// transport, so what the device holds afterwards is what a test reads to see what the session could not know.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The doubles hold nothing to release, and a faulted transport only forwards its disposal to the double it wraps.")]
public sealed partial class FaultInjectingTransportTests : IAsyncDisposable
{
	// The longest a test that drives a host through a drop may take: the wait of a session that is not told the connection is closed does not end, so a regression would hang the run and not fail it.
	private const int HANG_GUARD = 60_000;

	// What the in-memory device answers after the echo: the prompt outside the configuration mode, and the reply of a commit with the prompt of the configuration mode.
	private const string PROMPT_OUTSIDE_CONFIG = LabHost.DEVICE_HOST + ">";

	private const string COMMIT_REPLY_AND_PROMPT = "commit complete\r\n" + LabHost.DEVICE_HOST + "(cfg)#";

	private readonly ManualTimeProvider _clock = new();

	private readonly List<ServiceProvider> _providers = [];

	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-fault-" + Guid.NewGuid().ToString("N"));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}

		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private ServiceProvider Track(ServiceProvider provider)
	{
		_providers.Add(provider);
		return provider;
	}

	private ServiceProvider Host(FaultPlan faults, Action<NetTillerOptions>? configure = null) => Track(FaultHost.Build(_clock, faults, configure));

	// Stages the lines of the lab session on a host whose answer to one line arrives in two pieces after the gap, with the conversation recorded outside the faults. Reports the result and the time from the write of that line to the write of the line after it, which is when the
	// session stopped waiting for the end of the answer. The terminator is the one that the configuration read also ends at (see ConfigOptions.PromptSuffix).
	private async Task<(ConfigResult Result, TimeSpan Wait, InMemoryDevice Device)> SplitAsync(string line, int tail, TimeSpan gap, CancellationToken cancellationToken, string terminator = "#")
	{
		ServiceProvider provider = Track(FaultHost.Build(_clock, decorators => _ = decorators.AddRecording().AddFaultInjection(FaultPlan.Empty.SplitPrompt(line, tail, gap)), sessionLogDirectory: _directory));
		InMemoryDevice device = FaultHost.Device(provider);
		ConfigResult result = await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(FaultHost.Target(), async (session, token) =>
			await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false, PromptSuffix = terminator }, token), cancellationToken);
		SessionRecording recording = await RecordingOfAsync(provider);
		TranscriptEntry[] writes = [.. recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Write)];
		int split = Array.FindIndex(writes, entry => entry.Text!.StartsWith(line, StringComparison.Ordinal));
		return (result, writes[split + 1].Offset - writes[split].Offset, device);
	}

	/// <summary>
	/// Verifies a connection that drops right after the commit line was written. Documented: "When the connection drops, or the device goes silent or floods, after the commit command was written, the commit may or may not have landed: the call fails with a
	/// DeviceCommitOutcomeUnknownException, which is not retriable and has the impact Unknown ... and never with a plain connection error that a retry would repeat", and "The session gives up. The failure comes from the channel, so IsShellStateKnown is false". The device did apply the commit, which is what the session could not know.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task DropAfter_OnTheCommitLine_FailsWithAnUnknownCommitOutcome_AndThePoisonedSessionIsNotVouchedFor()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.DropAfter("commit"));
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, FaultHost.StageAndCommitAsync, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown, false), (unknown.FailureKind, unknown.IsRetriable, unknown.DeviceStateImpact, unknown.CommitConfirmed));
		Assert.False(shellStateKnown);
		Assert.Equal(1, device.Commits);
		Assert.Equal(["set a", "set b"], device.Running);
	}

	/// <summary>
	/// Verifies a connection that drops after the commit completed, on the line that leaves the configuration mode. Documented: "A lost connection after a commit is an unknown outcome ... the impact Unknown (Changed for a confirmed commit)", and the table of section 8.3: the
	/// commit completes and a later step of the same send fails, so the change is on the device. The exception reports the confirmed shape of the unknown outcome.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task DropAfter_OnALaterStepOfACommittedSend_FailsWithAnUnknownOutcomeThatIsKnownToHaveChangedTheDevice()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.DropAfter("exit").DropAfter("exit discard"));
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => LabHost.RunSessionAsync(provider.GetRequiredService<INetTillerClient>(), LabHost.SessionLines(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Changed, true), (failure.FailureKind, failure.IsRetriable, failure.DeviceStateImpact, failure.CommitConfirmed));
		Assert.Equal(1, device.Commits);
		Assert.Equal(["set a", "set b"], device.Running);
	}

	/// <summary>
	/// Verifies a connection that drops before the commit line reaches the device. Documented: "A connection that breaks while the commit line itself is written is also reported as the connection failure it is, not retriable, because the device may have received the line",
	/// the table of exceptions (a lost connection is a DeviceConnectionException, ConnectFailed, impact Unknown), and section 17.1: "An operation that ends in a way that leaves the shell state unknown (a cancellation, a timeout, the output limit, a closed
	/// channel) poisons the session", so the session does not vouch for its shell. The device never saw the commit: nothing is in force and the lines are still staged.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task DropBefore_OnTheCommitLine_FailsAsTheConnectionFailureItIs_AndTheDeviceNeverSawTheCommit()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.DropBefore("commit"));
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, FaultHost.StageAndCommitAsync, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceConnectionException lost = Assert.IsType<DeviceConnectionException>(failure);
		Assert.Equal((NetTillerFailureKind.ConnectFailed, false, DeviceStateImpact.Unknown), (lost.FailureKind, lost.IsRetriable, lost.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(0, device.Commits);
		Assert.Empty(device.Running);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies a slow device that answers within the read timeout. Documented: "Every wait is a WaitForDataAsync for the time that is left, cut into slices of at most one second", so the answer is read as soon as it arrives: the command succeeds and exactly the delay
	/// has passed on the manual clock, with no real sleep.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Delay_ShorterThanTheReadTimeout_AnswersAfterExactlyTheDelayOnTheManualClock()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)));
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, _) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			TimeSpan before = _clock.Elapsed;
			_ = await session.SendCommandAsync("show version", cancellationToken: token);
			elapsed = _clock.Elapsed - before;
		}, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(failure);
		Assert.Equal(TimeSpan.FromSeconds(3), elapsed);
	}

	/// <summary>
	/// Observes a device whose answer comes at the edge of the read timeout of five seconds: one tick before it runs out and exactly when it runs out. The documentation says that the read timeout is the maximum wait and names no rule for the instant itself, so this test records
	/// the behaviour and is not a statement of the documentation: an answer that is released one tick early is read, and an answer that is released at the instant the timeout runs out is not, the command failing with the read timeout (the echo wait ended at that instant too, and the
	/// read of the reply then has no time left, though the text is already there).
	/// </summary>
	/// <param name="ticksBeforeTheTimeout">How many ticks before the read timeout the answer is released.</param>
	/// <param name="succeeds">Whether the command is observed to succeed.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(1, true)]
	[InlineData(0, false)]
	public async Task Delay_AtTheEdgeOfTheReadTimeout_IsObservedToBeReadOnlyWhenItIsEarlierThanTheTimeout(int ticksBeforeTheTimeout, bool succeeds)
	{
		// Arrange
		TimeSpan delay = TimeSpan.FromSeconds(5) - TimeSpan.FromTicks(ticksBeforeTheTimeout);
		ServiceProvider provider = Host(FaultPlan.Empty.Delay("show version", delay), static options => options.ReadTimeout = TimeSpan.FromSeconds(5));
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, _) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			TimeSpan before = _clock.Elapsed;
			try
			{
				_ = await session.SendCommandAsync("show version", cancellationToken: token);
			}
			finally
			{
				elapsed = _clock.Elapsed - before;
			}
		}, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.True(succeeds || failure is DeviceReadTimeoutException, failure?.GetType().Name);
		Assert.Equal(delay, elapsed);
	}

	/// <summary>
	/// Verifies a device whose whole answer is late, the echo of the command included, by more than the wait for the echo. Documented: the echo is awaited for "min(10 s, effective read timeout)", "so a device that never echoes fails ... with DeviceReadTimeoutException"
	/// (section 17.4: "The wait for the echo is the read timeout capped at 10 s ... the read timeout, or after ten seconds"); once the command was written the exception is not retriable and has the impact Unknown; and section 17.1: an operation that ends in a timeout "poisons the session". The wait that ends is
	/// the echo wait, not the wait for the reply: it is exactly the read timeout when that is shorter than ten seconds and exactly ten seconds when it is longer, on the manual clock.
	/// </summary>
	/// <param name="readTimeoutSeconds">The read timeout of the host.</param>
	/// <param name="waitedSeconds">How long the call waited on the manual clock.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(5, 5)]
	[InlineData(20, 10)]
	public async Task Delay_LongerThanTheEchoWait_FailsWithAFinalReadTimeout_AndThePoisonedSessionIsNotVouchedFor(int readTimeoutSeconds, int waitedSeconds)
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(30)), options => options.ReadTimeout = TimeSpan.FromSeconds(readTimeoutSeconds));
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			TimeSpan before = _clock.Elapsed;
			try
			{
				_ = await session.SendCommandAsync("show version", cancellationToken: token);
			}
			finally
			{
				elapsed = _clock.Elapsed - before;
			}
		}, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceReadTimeoutException timeout = Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.Equal((NetTillerFailureKind.ReadTimeout, false, DeviceStateImpact.Unknown), (timeout.FailureKind, timeout.IsRetriable, timeout.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(TimeSpan.FromSeconds(waitedSeconds), elapsed);
	}

	/// <summary>
	/// Verifies a device that echoes the command at once and sends its prompt late, which the fault expresses by cutting the prompt off the end of the answer. The echo is read at once, so the wait that ends is the wait for the reply, which is the whole read timeout whatever
	/// its length: five seconds when the read timeout is five, and twenty when it is twenty (and not the ten seconds of the echo wait). Documented: the table of options, "ReadTimeout: Maximum wait", and the same timeout that is not retriable, impact Unknown and poisoned session as above.
	/// </summary>
	/// <param name="readTimeoutSeconds">The read timeout of the host, which is also how long the call waited on the manual clock.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(5)]
	[InlineData(20)]
	public async Task SplitPrompt_WithThePromptLaterThanTheReadTimeout_FailsAfterTheWholeReadTimeout_BecauseTheEchoCameAtOnce(int readTimeoutSeconds)
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.SplitPrompt("show version", PROMPT_OUTSIDE_CONFIG.Length, TimeSpan.FromMinutes(5)), options => options.ReadTimeout = TimeSpan.FromSeconds(readTimeoutSeconds));
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			TimeSpan before = _clock.Elapsed;
			try
			{
				_ = await session.SendCommandAsync("show version", cancellationToken: token);
			}
			finally
			{
				elapsed = _clock.Elapsed - before;
			}
		}, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceReadTimeoutException timeout = Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.Equal((NetTillerFailureKind.ReadTimeout, false, DeviceStateImpact.Unknown), (timeout.FailureKind, timeout.IsRetriable, timeout.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(TimeSpan.FromSeconds(readTimeoutSeconds), elapsed);
	}

	/// <summary>
	/// Verifies a slow device whose whole commit answer is late, the echo of the commit line included. Documented: the echo of the commit line "is read (up to 10 s, when echo verification is on)", and "When the connection drops, or the device goes silent or floods, after the
	/// commit command was written, the commit may or may not have landed: the call fails with a DeviceCommitOutcomeUnknownException" (the inner failure is the read timeout). The wait that ends is the echo wait, exactly ten seconds on the manual clock, and not the thirty seconds
	/// of the commit wait that the call was given. The device applied the commit while the session was waiting.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Delay_OnTheCommitLine_LongerThanTheEchoWait_FailsWithAnUnknownCommitOutcomeAfterTheEchoWait()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.Delay("commit", TimeSpan.FromMinutes(5)));
		InMemoryDevice device = FaultHost.Device(provider);
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			_ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, token);
			TimeSpan before = _clock.Elapsed;
			try
			{
				_ = await session.CommitAsync(comment: null, TimeSpan.FromSeconds(30), token);
			}
			finally
			{
				elapsed = _clock.Elapsed - before;
			}
		}, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.IsType<DeviceReadTimeoutException>(unknown.InnerException);
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown), (unknown.FailureKind, unknown.IsRetriable, unknown.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(1, device.Commits);
		Assert.Equal(TimeSpan.FromSeconds(10), elapsed);
	}

	/// <summary>
	/// Verifies a device that echoes the commit line at once and sends its reply late (the fault cuts the reply and the prompt off the end of the answer). Documented: "The wait of the commit is ConfigOptions.CommitTimeout" and "When the commit wait elapses the result is
	/// DeviceCommitOutcomeUnknownException, not a read timeout" (the inner failure is the read timeout). The echo is read at once, so the wait that ends is the commit wait that the call was given: exactly thirty seconds on the manual clock. The device applied the commit.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task SplitPrompt_OnTheCommitReply_LaterThanTheCommitWait_FailsWithAnUnknownCommitOutcomeAfterTheCommitWait()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.SplitPrompt("commit", COMMIT_REPLY_AND_PROMPT.Length, TimeSpan.FromMinutes(5)));
		InMemoryDevice device = FaultHost.Device(provider);
		TimeSpan elapsed = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) =>
		{
			_ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, token);
			TimeSpan before = _clock.Elapsed;
			try
			{
				_ = await session.CommitAsync(comment: null, TimeSpan.FromSeconds(30), token);
			}
			finally
			{
				elapsed = _clock.Elapsed - before;
			}
		}, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.IsType<DeviceReadTimeoutException>(unknown.InnerException);
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown), (unknown.FailureKind, unknown.IsRetriable, unknown.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(1, device.Commits);
		Assert.Equal(TimeSpan.FromSeconds(30), elapsed);
	}

	/// <summary>
	/// Verifies a flood of garbage as the answer to a command. Documented: "the failure of a command that floods its read is a DeviceOutputLimitExceededException, which is not retriable", the table of exceptions (OutputLimitExceeded, not retriable, impact Unknown; the message
	/// quotes none of the output), and "An operation that ends in a way that leaves the shell state unknown (... the output limit ...) poisons the session".
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task FloodGarbage_OnACommand_FailsWithTheOutputLimit_AndThePoisonedSessionIsNotVouchedFor()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.FloodGarbage("show version", 5000), static options => options.MaxBufferedOutputLength = 1000);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendCommandAsync("show version", cancellationToken: token), null, TestContext.Current.CancellationToken);

		// Assert
		DeviceOutputLimitExceededException limit = Assert.IsType<DeviceOutputLimitExceededException>(failure);
		Assert.Equal((NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.Unknown, 1000), (limit.FailureKind, limit.IsRetriable, limit.DeviceStateImpact, limit.Limit));
		Assert.Contains("1000", limit.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("q7!Zr", limit.Message, StringComparison.Ordinal);
		Assert.False(shellStateKnown);
	}

	/// <summary>
	/// Verifies the edge of the output limit with a flood of garbage. A line of noise is fifteen characters on the wire and fourteen to the limit, which "counts characters after line-feed normalization" (the table of options, the row of MaxBufferedOutputLength). A flood of
	/// 1050 characters is seventy lines, which count 980 characters: exactly the limit of the host, so it is not over it, no prompt ever comes and the read times out ("the most characters a session buffers"); a flood of one line more is over it and fails with the output limit.
	/// </summary>
	/// <param name="characters">The least number of characters of the flood.</param>
	/// <param name="overTheLimit">Whether the flood counts more than the limit of 980 characters.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(1050, false)]
	[InlineData(1051, true)]
	public async Task FloodGarbage_AtTheOutputLimit_IsNotOverIt_AndOneLineMoreIs(int characters, bool overTheLimit)
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.FloodGarbage("show version", characters), static options => options.MaxBufferedOutputLength = 980);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendCommandAsync("show version", cancellationToken: token), null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(overTheLimit ? typeof(DeviceOutputLimitExceededException) : typeof(DeviceReadTimeoutException), failure?.GetType());
		Assert.False(shellStateKnown);
	}

	/// <summary>
	/// Verifies a flood of garbage after the commit line. Documented: "When the connection drops, or the device goes silent or floods, after the commit command was written ... the call fails with a DeviceCommitOutcomeUnknownException, which is not retriable and has the
	/// impact Unknown"; the output limit is the inner failure. The device applied the commit.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task FloodGarbage_OnTheCommitLine_FailsWithAnUnknownCommitOutcomeThatWrapsTheOutputLimit()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.FloodGarbage("commit", 5000), static options => options.MaxBufferedOutputLength = 1000);
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, FaultHost.StageAndCommitAsync, null, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		DeviceOutputLimitExceededException inner = Assert.IsType<DeviceOutputLimitExceededException>(unknown.InnerException);
		Assert.Equal(1000, inner.Limit);
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown, false), (unknown.FailureKind, unknown.IsRetriable, unknown.DeviceStateImpact, unknown.CommitConfirmed));
		Assert.Contains("1000", inner.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("q7!Zr", inner.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("q7!Zr", unknown.Message, StringComparison.Ordinal);
		Assert.False(shellStateKnown);
		Assert.Equal(1, device.Commits);
	}

	/// <summary>
	/// Verifies that a flood of escape sequences longer than the output limit fails with that limit on a platform that keeps them and on one that removes them.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(LabDriver.DEVICE_TYPE)]
	[InlineData(FaultHost.STRIPPING_TYPE)]
	public async Task FloodAnsi_OnACommand_FailsWithTheOutputLimit_WhetherOrNotThePlatformRemovesEscapeSequences(string deviceType)
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.FloodAnsi("show version", 5000), static options => options.MaxBufferedOutputLength = 1000);

		// Act
		(NetTillerException? failure, _) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendCommandAsync("show version", cancellationToken: token), FaultHost.Target(deviceType), TestContext.Current.CancellationToken);

		// Assert
		DeviceOutputLimitExceededException exception = Assert.IsType<DeviceOutputLimitExceededException>(failure);
		Assert.Equal(1000, exception.Limit);
	}

	/// <summary>
	/// Verifies the edge of the output limit with a flood of escape sequences of five characters each, on a platform that leaves them in the text: a flood exactly as long as the limit is not over it, so no prompt comes and the read times out, and a flood of one sequence more
	/// is over it and fails with the output limit.
	/// </summary>
	/// <param name="characters">The least number of characters of the flood.</param>
	/// <param name="overTheLimit">Whether the flood is longer than the limit of 1000 characters.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(1000, false)]
	[InlineData(1001, true)]
	public async Task FloodAnsi_AtTheOutputLimit_IsNotOverIt_AndOneSequenceMoreIs(int characters, bool overTheLimit)
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.FloodAnsi("show version", characters), static options => options.MaxBufferedOutputLength = 1000);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendCommandAsync("show version", cancellationToken: token), null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(overTheLimit ? typeof(DeviceOutputLimitExceededException) : typeof(DeviceReadTimeoutException), failure?.GetType());
		Assert.False(shellStateKnown);
	}

	/// <summary>
	/// Observes a prompt of the configuration mode that arrives in two pieces on the line that enters the mode. The read of that line ends at the prompt of the mode, which the first piece does not match, so the read has no prompt to assemble and waits for the next piece like
	/// any other wait: the session writes the next line exactly the gap after the line that entered the mode, even for a gap far beyond the 250 ms piece wait of section 17.1, and the lines are staged. This is not the prompt assembly of 17.1 (see the tests that follow); it records
	/// that a split answer is tolerated and what it costs.
	/// </summary>
	/// <param name="gapMilliseconds">The gap between the two pieces.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(100)]
	[InlineData(300)]
	[InlineData(2000)]
	public async Task SplitPrompt_OnTheLineThatEntersTheMode_IsWaitedForWholeWhateverTheGap(int gapMilliseconds)
	{
		// Act
		(ConfigResult result, TimeSpan wait, InMemoryDevice device) = await SplitAsync("configure", 2, TimeSpan.FromMilliseconds(gapMilliseconds), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(gapMilliseconds), wait);
		Assert.StartsWith("configure\nlab1.example.test(cfg)#set a\n", result.Output, StringComparison.Ordinal);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies a prompt that the read takes for unfinished and that arrives in time. The first staged line is answered with its echo and a prompt whose last character comes later; the configuration read also ends at the terminator ")" of the options, which the first piece
	/// ends in, so the read matched the base prompt and the line stops in a character that is no terminator of the platform. Documented (section 17.1): "When a read matched the base prompt but the line stops in the middle of a word and ends in no terminator, the rest of the
	/// prompt is probably on its way: the read waits for the next piece, at most 250 ms per piece and 2 s in all". The next piece comes within the piece wait, so the session writes the next line exactly the gap after the line, with the whole prompt in the output of the first, and
	/// the lines are staged. The fault gives the read one piece to wait for, so the 2 s in all is not reached by it.
	/// </summary>
	/// <param name="gapMilliseconds">The gap between the two pieces: within the 250 ms piece wait, and exactly at it.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(100)]
	[InlineData(250)]
	public async Task SplitPrompt_OfAPromptTheReadTakesForUnfinished_IsAssembledWithinThePieceWait(int gapMilliseconds)
	{
		// Act
		(ConfigResult result, TimeSpan wait, InMemoryDevice device) = await SplitAsync("set a", 1, TimeSpan.FromMilliseconds(gapMilliseconds), TestContext.Current.CancellationToken, terminator: ")");

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(gapMilliseconds), wait);
		Assert.Contains("set a\nlab1.example.test(cfg)#set b\n", result.Output, StringComparison.Ordinal);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies the other side of the piece wait: a prompt the read takes for unfinished whose next piece comes later than 250 ms is not waited for beyond the allowance. Documented (section 17.1): the read waits "at most 250 ms per piece". The session writes the next line exactly
	/// 250 ms after the line, whether the piece would have come one millisecond later or two seconds later, and not when the piece comes; the lines are staged all the same. What the read does with the piece that comes afterwards is not documented, so the test does not assert it.
	/// </summary>
	/// <param name="gapMilliseconds">The gap between the two pieces: one millisecond beyond the piece wait, and a gap of the length of the whole 2 s allowance.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(251)]
	[InlineData(2000)]
	public async Task SplitPrompt_OfAPromptTheReadTakesForUnfinished_IsNotWaitedForBeyondThePieceWait(int gapMilliseconds)
	{
		// Act
		(ConfigResult _, TimeSpan wait, InMemoryDevice device) = await SplitAsync("set a", 1, TimeSpan.FromMilliseconds(gapMilliseconds), TestContext.Current.CancellationToken, terminator: ")");

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(250), wait);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies a password that has expired. Documented: the open "fails with a DeviceAuthenticationException as soon as the output ends in one: nothing is typed in answer, the message is fixed text"; the table of exceptions (AuthenticationFailed, not retriable, impact None,
	/// and IsDeviceRefusal false). A recording put outside the faults sees the question as the only text of the device and one write of the session, the Enter key that every open sends, which is what "nothing is typed" means.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task ExpirePassword_AtTheOpen_FailsAtOnceAsAnAuthenticationFailure_AndNothingIsTypedInAnswer()
	{
		// Arrange
		ServiceProvider provider = Track(FaultHost.Build(_clock, static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty.ExpirePassword()), sessionLogDirectory: _directory));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(FaultHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken));
		SessionRecording recording = await RecordingOfAsync(provider);

		// Assert
		Assert.Equal((NetTillerFailureKind.AuthenticationFailed, false, DeviceStateImpact.None, false), (failure.FailureKind, failure.IsRetriable, failure.DeviceStateImpact, failure.IsDeviceRefusal));
		Assert.Equal("The device asked for a new password during login: the password of the account has expired. Nothing was typed in answer. Reset the password out of band.", failure.Message);
		Assert.Equal(["\n"], Texts(recording, TranscriptDirection.Write));
		Assert.Equal([EXPIRED_QUESTION], Texts(recording, TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that the question can be given: the open fails at once with the same authentication failure and the same fixed message whatever the program that changes the password asks, which here is the question of a Linux system, of a system that says the password is
	/// the current one, and of a device that announces the expiry and then asks for a password. A recording put outside the faults sees the given question as the only text of the device (and not the default question), and the Enter key as the only write.
	/// </summary>
	/// <param name="question">What the device shows in place of its banner and prompt.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData("(current) UNIX password: ")]
	[InlineData("Enter your current password: ")]
	[InlineData("Your password has expired.\r\nPassword: ")]
	public async Task ExpirePassword_WithTheQuestionGiven_FailsTheOpenAtOnce_AndTheDeviceShowsThatQuestion(string question)
	{
		// Arrange
		ServiceProvider provider = Track(FaultHost.Build(_clock, decorators => _ = decorators.AddRecording().AddFaultInjection(FaultPlan.Empty.ExpirePassword(question)), sessionLogDirectory: _directory));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(FaultHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken));
		SessionRecording recording = await RecordingOfAsync(provider);

		// Assert
		Assert.Equal("The device asked for a new password during login: the password of the account has expired. Nothing was typed in answer. Reset the password out of band.", failure.Message);
		Assert.Equal([question], Texts(recording, TranscriptDirection.Read));
		Assert.Equal(["\n"], Texts(recording, TranscriptDirection.Write));
	}

	/// <summary>
	/// Verifies a connection that drops before the first staged line reaches the device. Documented: a lost connection is a DeviceConnectionException (ConnectFailed, impact Unknown), not retriable once a line was written, and section 17.1: a closed channel poisons the session.
	/// The device never saw the line, so nothing is staged.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task DropBefore_OnTheFirstStagedLine_FailsAsTheConnectionFailureItIs_AndNothingIsStaged()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.DropBefore("set a"));
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, token), null, TestContext.Current.CancellationToken);

		// Assert
		DeviceConnectionException lost = Assert.IsType<DeviceConnectionException>(failure);
		Assert.Equal((NetTillerFailureKind.ConnectFailed, false, DeviceStateImpact.Unknown), (lost.FailureKind, lost.IsRetriable, lost.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies a connection that drops right after the first staged line was written. The device took the line, which is what the session could not know. Documented: the table of exceptions, "DeviceReadException: ReadFailed, impact Unknown: the channel closed
	/// mid-read", not retriable once a line was written; the session was waiting for the echo of the line when the channel closed. The session is poisoned (section 17.1).
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task DropAfter_OnTheFirstStagedLine_FailsAsAChannelThatClosedMidRead_AndTheDeviceHoldsTheLine()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.DropAfter("set a"));
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await FaultHost.FailureOfAsync(provider, async (session, token) => _ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, token), null, TestContext.Current.CancellationToken);

		// Assert
		DeviceReadException closed = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal((NetTillerFailureKind.ReadFailed, false, DeviceStateImpact.Unknown), (closed.FailureKind, closed.IsRetriable, closed.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(["set a"], device.Candidate);
	}
}
