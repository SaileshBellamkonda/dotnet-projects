// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, lab rows: what a real OpenSSH server does to a client at its limits, and what NetTiller does about it: connections dropped before login because the server is full (<c>MaxStartups</c>),
/// an idle command that outlives the keep-alive window of the server (<c>ClientAliveInterval</c>), and a server whose session processes are frozen (<c>SIGSTOP</c>), which is a peer that is there on the
/// network and says nothing. Every change to the server is undone by <see cref="SshLab.RestoreAsync"/> in a <see langword="finally"/> block, and every wait ends on an observed fact (a log line, the title of the
/// listener, a process that is gone); the few pauses are the server's own clock, where the clock is what is under test.
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerLimitsTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string DROP_PATTERN = "drop connection #";

	private const string CLIENT_TIMEOUT_LINE = "client not responding";

	private static readonly string[] _maxStartupsOne = ["LogLevel INFO", "MaxStartups 1:100:1"];

	private static readonly string[] _shortKeepAlive = ["LogLevel INFO", "ClientAliveInterval 2", "ClientAliveCountMax 2"];

	#region MaxStartups

	/// <summary>
	/// Verifies a full server: while one connection sits in the login phase, <c>MaxStartups 1:100:1</c> drops every other new connection before the banner. Three concurrent commands (all the sessions the
	/// client may open) and then a probe all fail at once with a <see cref="DeviceConnectionException"/>; the probe also proves the three slots were handed back, because a slot that a failed attempt kept would
	/// have made it wait for <c>SessionAcquireTimeout</c> and fail as a busy device. The server logs the drops, none of the attempts reaches authentication, and the same client works as soon as the held
	/// connection is gone.
	/// </summary>
	/// <remarks>
	/// The log is evidence that drops happened, not a count of them: <c>sshd</c> throttles the <c>drop connection</c> line whatever the log level (observed on 10.3: 3 lines for a burst of 12 dropped
	/// connections at <c>INFO</c>, <c>VERBOSE</c> and <c>DEBUG</c> alike; 5 lines for 12 connections 0.3 s apart and none for a burst twelve seconds later). The test therefore asserts that between one and
	/// four lines were logged, and that no login line was.
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task MaxStartups_WhileAConnectionIsHeldBeforeLogin_DropsEveryNewConnectionAtOnce_AndTheClientWorksWhenItIsGone()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_maxStartupsOne, testToken);
			using LabClient client = LabClient.Create(lab.Target, options =>
			{
				options.MaxConcurrentSessionsPerDevice = 3;
				options.SessionAcquireTimeout = TimeSpan.FromSeconds(3);
			});
			int dropsBefore = await lab.CountLogAsync(DROP_PATTERN, testToken);
			int loginsBefore = await lab.CountLogAsync("Accepted|Failed", testToken);
			await lab.HoldPreAuthConnectionAsync(testToken);

			// Act
			long start = Stopwatch.GetTimestamp();
			Exception?[] concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => FailureOfAsync(() => client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken))));
			DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, testToken);
			TimeSpan refusedFor = Stopwatch.GetElapsedTime(start);

			// The marker of the log sync is itself a connection, and the held one would drop it: release first, then read the log.
			_ = await lab.WaitForLogCountAsync(DROP_PATTERN, dropsBefore + 1, testToken);
			await lab.ReleasePreAuthConnectionsAsync(testToken);
			await lab.SyncLogAsync(testToken);
			int dropsWhileHeld = await lab.CountLogAsync(DROP_PATTERN, testToken);
			int loginsWhileHeld = await lab.CountLogAsync("Accepted|Failed", testToken);
			CommandResult afterRelease = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);

			// Assert
			Assert.All(concurrent, static failure => Assert.IsType<DeviceConnectionException>(failure));
			Assert.False(probe.Connected);
			Assert.Equal(nameof(DeviceConnectionException), probe.ErrorKind);
			Assert.True(refusedFor < TimeSpan.FromSeconds(10), $"Four refused connections took {refusedFor}; a dropped connection must fail at once.");
			Assert.InRange(dropsWhileHeld, dropsBefore + 1, dropsBefore + 4);
			Assert.Equal(loginsBefore, loginsWhileHeld);
			Assert.Equal("Linux", afterRelease.Output.Trim());
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies what concurrent logins get from a server that allows one connection in the login phase (<c>MaxStartups 1:100:1</c>) when nothing holds it: the three sessions the client may open at once race for
	/// the one place, so how many are dropped depends on timing, but never what each outcome is. Every command either ran or failed with a <see cref="DeviceConnectionException"/>, at least one ran (the first
	/// connection always finds the place free), the server logged a drop line when something was dropped and never more lines than drops (the line is throttled, see the first test), and a sequential rerun of
	/// all three succeeds.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task MaxStartups_WithConcurrentSessions_EveryCommandEitherRunsOrIsDropped_AndAtLeastOneRuns()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_maxStartupsOne, testToken);
			using LabClient client = LabClient.Create(lab.Target, options => options.MaxConcurrentSessionsPerDevice = 3);
			int dropsBefore = await lab.CountLogAsync(DROP_PATTERN, testToken);

			// The key scan of the reload may still occupy the one place, and the three sessions would all be dropped.
			await lab.WaitForNoPendingStartupsAsync(testToken);

			// Act
			Exception?[] concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => FailureOfAsync(() => client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken))));

			// The marker of the log sync is a connection too: it must not meet a connection that is still in its login phase.
			await lab.WaitForNoPendingStartupsAsync(testToken);
			await lab.SyncLogAsync(testToken);
			int drops = await lab.CountLogAsync(DROP_PATTERN, testToken) - dropsBefore;
			List<CommandResult> rerun = [];
			for (int attempt = 0; attempt < 3; attempt++)
			{
				rerun.Add(await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken));
			}

			// Assert
			Exception[] failures = [.. concurrent.OfType<Exception>()];
			Assert.All(failures, static failure => Assert.IsType<DeviceConnectionException>(failure));
			Assert.InRange(failures.Length, 0, 2);
			Assert.InRange(drops, Math.Min(failures.Length, 1), failures.Length);
			Assert.All(rerun, static result => Assert.Equal("Linux", result.Output.Trim()));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Keep-alive

	/// <summary>
	/// Verifies an idle command on a server that keeps the connection alive (<c>ClientAliveInterval 2</c>, <c>ClientAliveCountMax 2</c>: about six seconds of silence at most). With a client keep-alive of 30
	/// seconds (longer than that window, and than the default of <see cref="SshOptions.KeepAliveInterval"/>, so the client sends nothing within it) the command still prints its output after nine seconds: the transport answers the keep-alive
	/// requests of the server on the shell channel, so the server never counts the client as silent and logs no <c>client not responding</c>.
	/// </summary>
	/// <remarks>
	/// The negative control, the same server cutting the same session when the answers are left to the SSH library, is <c>ServerProbe2x2_WithTheProbesLeftToTheLibrary_TheServerCutsTheSession</c> in the tests of the SSH
	/// transport package.
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ClientAlive_AnIdleCommandLongerThanTheServerWindow_SurvivesWhenTheClientKeepAliveIsLonger_BecauseTheServerProbesAreAnswered()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_shortKeepAlive, testToken);
			using LabClient client = LabClient.Create(lab.Target, options => options.ReadTimeout = TimeSpan.FromSeconds(30), ssh => ssh.KeepAliveInterval = TimeSpan.FromSeconds(30));
			int timeoutsBefore = await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, testToken);

			// Act
			long start = Stopwatch.GetTimestamp();
			CommandResult idle = await client.Client.SendCommandAsync(client.Target, "sleep 9; echo still-here", cancellationToken: testToken);
			TimeSpan took = Stopwatch.GetElapsedTime(start);
			await lab.SyncLogAsync(testToken);

			// Assert
			Assert.Equal("still-here", idle.Output.Trim());
			Assert.True(took >= TimeSpan.FromSeconds(9), $"The command took {took}; the keep-alive window of the server (about 6 s) was never crossed.");
			Assert.Equal(timeoutsBefore, await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the same command with a client keep-alive shorter than the window of the server: with <see cref="SshOptions.KeepAliveInterval"/> of one second, below the six second window, the command prints its
	/// output after nine seconds and the server logs no <c>client not responding</c> for it. The server settings are read back from <c>sshd</c> first, so the test shows that the window it crosses is the one it sets.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ClientAlive_AnIdleCommandLongerThanTheServerWindow_SurvivesWhenTheClientKeepAliveIsShorter()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_shortKeepAlive, testToken);
			string effective = await lab.ExecAsync($"sshd.pam -T -f {SshLabScripts.CONFIG_FILE} | grep -i -E '^clientalive(interval|countmax) '", testToken);
			using LabClient client = LabClient.Create(lab.Target, options => options.ReadTimeout = TimeSpan.FromSeconds(30), ssh => ssh.KeepAliveInterval = TimeSpan.FromSeconds(1));
			int timeoutsBefore = await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, testToken);

			// Act
			long start = Stopwatch.GetTimestamp();
			CommandResult idle = await client.Client.SendCommandAsync(client.Target, "sleep 9; echo still-here", cancellationToken: testToken);
			TimeSpan took = Stopwatch.GetElapsedTime(start);
			await lab.SyncLogAsync(testToken);

			// Assert
			Assert.Equal("clientalivecountmax 2\nclientaliveinterval 2", string.Join('\n', effective.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)));
			Assert.Equal("still-here", idle.Output.Trim());
			Assert.True(took >= TimeSpan.FromSeconds(9), $"The command took {took}; the keep-alive window of the server (about 6 s) was never crossed.");
			Assert.Equal(timeoutsBefore, await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Frozen server

	/// <summary>
	/// Verifies a peer that is on the network and says nothing. The session processes of the server are frozen with <c>SIGSTOP</c> while a command that would have answered after three seconds is in flight: the
	/// client gives up after its <c>ReadTimeout</c> with a <see cref="DeviceReadTimeoutException"/> (not later, not never), the failed attempt closes its session without abandoning the close
	/// (<c>nettiller.session.dispose.abandoned</c> stays 0: the close of the stalled session finished well inside <c>SessionCloseTimeout</c>; the mechanism was not traced) and hands its only slot back, so a second command on the same client does not wait for <c>SessionAcquireTimeout</c>, and once the processes continue the server has no session
	/// of the stalled client left.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FrozenServer_FailsWithAReadTimeoutInTime_ReleasesTheSlot_AndLeavesNoSessionBehind()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		TimeSpan readTimeout = TimeSpan.FromSeconds(4);
		TimeSpan closeTimeout = TimeSpan.FromSeconds(3);

		try
		{
			using LabClient client = LabClient.Create(lab.Target, options =>
			{
				options.ReadTimeout = readTimeout;
				options.SessionCloseTimeout = closeTimeout;
				options.MaxConcurrentSessionsPerDevice = 1;
				options.SessionAcquireTimeout = TimeSpan.FromSeconds(8);
			});

			// Whatever the previous test's restore left (its login to check the password) must be gone: it would be frozen too, and its end is not this test's.
			await WaitForNoSessionProcessesAsync(lab, testToken);

			// Act
			long start = Stopwatch.GetTimestamp();
			Task<CommandResult> frozen = client.Client.SendCommandAsync(client.Target, "sleep 3; echo late", cancellationToken: testToken);

			// The command is in flight once its sleep runs: the connect, the login and the preparation of the session are behind us, and what is frozen is the wait for the answer.
			await WaitForProcessAsync(lab, "^sleep 3$", testToken);
			IReadOnlyList<int> sessions = await lab.FindSessionProcessesAsync(testToken);
			await lab.SignalAsync("STOP", sessions, testToken);
			DeviceReadTimeoutException timedOut = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => frozen);
			TimeSpan timedOutAfter = Stopwatch.GetElapsedTime(start);
			long abandonedByTheFailure = client.AbandonedCloses;
			await lab.SignalAsync("CONT", sessions, testToken);
			await WaitForNoSessionProcessesAsync(lab, testToken);
			long secondStart = Stopwatch.GetTimestamp();
			CommandResult second = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);
			TimeSpan secondTook = Stopwatch.GetElapsedTime(secondStart);

			// Assert
			Assert.NotEmpty(sessions);
			Assert.Contains("4 seconds", timedOut.Message, StringComparison.Ordinal);
			Assert.InRange(timedOutAfter, readTimeout, readTimeout + closeTimeout + TimeSpan.FromSeconds(5));
			Assert.Equal("Linux", second.Output.Trim());
			Assert.True(secondTook < TimeSpan.FromSeconds(5), $"The second command took {secondTook}; the slot of the failed one was not handed back in time.");

			// The close of the session of a frozen peer was not abandoned (observed; the mechanism was not traced).
			Assert.Equal(0L, abandonedByTheFailure);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	private static async Task<Exception?> FailureOfAsync(Func<Task> action)
	{
		try
		{
			await action();
			return null;
		}
		catch (NetTillerException ex)
		{
			return ex;
		}
	}

	private static async Task WaitForProcessAsync(SshLab lab, string commandLinePattern, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));
		while ((await lab.TryExecAsync($"pgrep -f {SshLabScripts.Quote(commandLinePattern)}", limit.Token)).ExitCode != 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
		}
	}

	private static async Task WaitForNoSessionProcessesAsync(SshLab lab, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));
		while ((await lab.FindSessionProcessesAsync(limit.Token)).Count > 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
		}
	}
}
