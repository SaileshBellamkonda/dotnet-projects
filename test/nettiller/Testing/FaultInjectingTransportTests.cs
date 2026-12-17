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
