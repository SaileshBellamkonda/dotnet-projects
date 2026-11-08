// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, Telnet rows: the Telnet transport and the login of the Cisco-style driver against a real BusyBox <c>telnetd</c> in a container, behind a real pseudo-terminal. Until these rows existed,
/// Telnet was only ever played against the scripted servers of this assembly. What is new here is real: the option negotiation the server opens with is read and refused by <c>TelnetCodec</c>, the
/// line endings are the ones a PTY produces (<c>CR LF</c>, and <c>CR CR LF</c> in the greeting), the login is a real <c>/bin/login</c> that checks a real password, and a close is a real close.
/// </summary>
/// <param name="fixture">The Telnet server of this class.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RealTelnetTests(TelnetLabFixture fixture) : IClassFixture<TelnetLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>How many times the login with the trailing password prompt is repeated: the race it guards against was timing dependent.</summary>
	private const int GAPPED_LOGINS = 5;

	#region Login and commands

	/// <summary>
	/// Verifies the whole path against the real server: <c>cisco_ios_telnet</c> reads the login prompt through the negotiation bytes, answers the user name and the password, and runs commands in the shell
	/// the account owns. Output is clean (no echo of the command, no prompt, no negotiation bytes, <c>LF</c> line endings although the PTY sends <c>CR LF</c>), long commands and long outputs survive the PTY,
	/// and the prompt is the one the shell prints.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_CiscoIosTelnet_LogsInThroughTheRealLoginAndRunsCommands()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient client = TelnetClient(lab, lab.LoginTarget());
		string longArgument = new('A', 300);

		// Act
		CommandResult kernel = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);
		CommandResult user = await client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken);
		CommandResult lines = await client.Client.SendCommandAsync(client.Target, "printf 'a\\nb\\nc\\n'", cancellationToken: testToken);
		CommandResult sequence = await client.Client.SendCommandAsync(client.Target, "seq 1 3000", cancellationToken: testToken);
		CommandResult longCommand = await client.Client.SendCommandAsync(client.Target, $"echo {longArgument}", cancellationToken: testToken);
		CommandResult accented = await client.Client.SendCommandAsync(client.Target, "echo héllo", cancellationToken: testToken);

		// Assert
		Assert.Equal("Linux", kernel.Output);
		Assert.Equal(TelnetLabImage.PROMPT, kernel.Prompt);
		Assert.Equal(lab.User, user.Output);
		Assert.Equal("a\nb\nc", lines.Output);
		string[] counted = sequence.Output.Split('\n');
		Assert.Equal(3000, counted.Length);
		Assert.Equal("1", counted[0]);
		Assert.Equal("3000", counted[^1]);
		Assert.Equal(longArgument, longCommand.Output);
		Assert.Equal("héllo", accented.Output);
		Assert.All([kernel, user, lines, sequence, longCommand, accented], static result => Assert.DoesNotContain('\r', result.Output));
		Assert.All([kernel, user, lines, longCommand, accented], static result => Assert.DoesNotContain('ÿ', result.Output));
	}

	/// <summary>
	/// Verifies the connection probe over Telnet: it logs in, reports the prompt of the shell, and has nothing to report that only SSH has (no server version, no host key).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TestConnectionAsync_CiscoIosTelnet_ReportsThePromptAndNoSshDetails()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		using LabClient client = TelnetClient(lab, lab.LoginTarget());

		// Act
		DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(probe.Connected, probe.Error);
		Assert.Equal(TelnetLabImage.PROMPT, probe.Prompt);
		Assert.Null(probe.ServerVersion);
		Assert.Null(probe.HostKeyFingerprintSha256);
		Assert.Equal("cisco_ios", probe.DeviceType);
	}

	#endregion

	#region Login failures

	/// <summary>
	/// Verifies that a wrong password and an unknown user are refused with a <see cref="DeviceAuthenticationException"/> within the connection timeout and not a hang: the real <c>login</c> prints
	/// "Login incorrect" and asks for the user name again, which the driver reads as a refusal of the credentials (the refusal comes first in the text, so it is what ends the login) and never answers with a second
	/// password. The slot is released, so the next call with the right password works at once.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_CiscoIosTelnet_WithRefusedCredentials_FailsAsAuthenticationAndReleasesTheSlot()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient wrongPassword = TelnetClient(lab, lab.LoginTarget(), options => options.Password = "not-the-password");
		using LabClient unknownUser = TelnetClient(lab, lab.LoginTarget(), options => options.Username = "nobody-here");
		using LabClient good = TelnetClient(lab, lab.LoginTarget());

		// Act
		long start = Stopwatch.GetTimestamp();
		DeviceAuthenticationException refusedPassword = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => wrongPassword.Client.SendCommandAsync(wrongPassword.Target, "uname", cancellationToken: testToken));
		TimeSpan passwordTook = Stopwatch.GetElapsedTime(start);
		DeviceAuthenticationException refusedUser = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => unknownUser.Client.SendCommandAsync(unknownUser.Target, "uname", cancellationToken: testToken));
		DeviceProbeResult probe = await wrongPassword.Client.TestConnectionAsync(wrongPassword.Target, testToken);
		CommandResult afterwards = await good.Client.SendCommandAsync(good.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.Contains("the device refused the credentials", refusedPassword.Message, StringComparison.Ordinal);
		Assert.Contains("the device refused the credentials", refusedUser.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("not-the-password", refusedPassword + "\n" + string.Join('\n', wrongPassword.Logs.Entries), StringComparison.Ordinal);
		Assert.InRange(passwordTook, TimeSpan.Zero, TimeSpan.FromSeconds(10));
		Assert.False(probe.Connected);
		Assert.Equal(nameof(DeviceAuthenticationException), probe.ErrorKind);
		Assert.Equal("Linux", afterwards.Output);
	}

	/// <summary>
	/// Verifies that the right password is accepted when the password prompt trails the echo of the user name: against a login that echoes the user name and then, a moment later (1.5 s here), prints the password
	/// prompt, the client reads on past the echo and answers the prompt with the password, with no Enter sent into it. The same credentials work on the other port.
	/// </summary>
	/// <remarks>
	/// <para>
	/// <c>DeviceDriver.DialogLoginAsync</c> reads on until the channel has been quiet and sends the Enter only after a whole read timeout of silence; an Enter sent after the echo of the user name would land in the password prompt as an empty password. The 1.5 s gap is three times the 500 ms quiet period, so this row exercises the rule that nothing but the echo of the user name is
	/// never answered with an Enter against a real login program, and it logs in several times because that race depends on timing. Shorter gaps and a split echo are proven by the hermetic rows in <c>DialogLoginStateMachineTests</c>.
	/// </para>
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenThePasswordPromptTrailsTheUserNameEcho_LogsInWithTheRightPassword()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient gapped = TelnetClient(lab, lab.GappedTarget());
		using LabClient prompt = TelnetClient(lab, lab.LoginTarget());

		// Act
		List<string> gappedOutputs = [];
		for (int attempt = 0; attempt < GAPPED_LOGINS; attempt++)
		{
			gappedOutputs.Add((await gapped.Client.SendCommandAsync(gapped.Target, "uname", cancellationToken: testToken)).Output);
		}

		CommandResult control = await prompt.Client.SendCommandAsync(prompt.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.Equal(Enumerable.Repeat("Linux", GAPPED_LOGINS), gappedOutputs);
		Assert.Equal("Linux", control.Output);
	}

	/// <summary>
	/// Verifies that a login which is cancelled in the middle returns at once and leaves nothing behind: against the login that pauses before its password prompt, the call is cancelled while the real <c>login</c>
	/// program is waiting for the dialog, the call ends with the cancellation within a second, the server sees the socket close (its <c>login</c> process ends), and the slot is free for the next call.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenCancelledInTheMiddleOfTheLogin_ReturnsWithinASecondAndLeavesNoLoginBehind()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient gapped = TelnetClient(lab, lab.GappedTarget());
		using LabClient prompt = TelnetClient(lab, lab.LoginTarget());
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(testToken);

		// Act
		Task<CommandResult> running = gapped.Client.SendCommandAsync(gapped.Target, "uname", cancellationToken: cancel.Token);
		await lab.WaitForProcessAsync("login", present: true, testToken);
		long cancelledAt = Stopwatch.GetTimestamp();
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
		TimeSpan took = Stopwatch.GetElapsedTime(cancelledAt);
		await lab.WaitForProcessAsync("login", present: false, testToken);
		CommandResult afterwards = await prompt.Client.SendCommandAsync(prompt.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.True(took < TimeSpan.FromSeconds(1), $"The cancelled login took {took}.");
		Assert.Equal("Linux", afterwards.Output);
	}

	/// <summary>
	/// Verifies that a Telnet port nobody listens on is a connection error (<see cref="DeviceConnectionException"/>), reported at once, not an authentication failure and not a hang.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_ToAClosedTelnetPort_FailsWithAConnectionError()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		int closedPort = ClosedPorts.Reserve();
		DeviceTarget target = new(lab.Host, closedPort, "cisco_ios");
		using LabClient client = TelnetClient(lab, target);

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.Client.SendCommandAsync(target, "uname", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("Failed to connect", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Close

	/// <summary>
	/// Verifies a clean close from both sides: the logout the client sends at the end of a call ends the server's shell and its login (no session process is left behind), and a command that makes the
	/// shell exit by itself (<c>exit</c>) is reported as a closed channel, <see cref="DeviceReadException"/>, at once and not after the read timeout, with the slot released for the next call.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Close_AfterACallAndAfterTheShellExits_LeavesNoSessionBehindAndReleasesTheSlot()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient client = TelnetClient(lab, lab.LoginTarget());

		// Act
		CommandResult first = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);
		await lab.WaitForProcessAsync("login", present: false, testToken);
		long start = Stopwatch.GetTimestamp();
		DeviceReadException closed = await Assert.ThrowsAsync<DeviceReadException>(() => client.Client.SendCommandAsync(client.Target, "exit", cancellationToken: testToken));
		TimeSpan closeTook = Stopwatch.GetElapsedTime(start);
		await lab.WaitForProcessAsync("login", present: false, testToken);
		CommandResult second = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.Equal("Linux", first.Output);
		Assert.Contains("closed by the remote device", closed.Message, StringComparison.Ordinal);
		Assert.InRange(closeTook, TimeSpan.Zero, TimeSpan.FromSeconds(10));
		Assert.Equal("Linux", second.Output);
	}

	/// <summary>
	/// Verifies a server that drops the connection while a command is running (every process of the account is killed, so the pseudo-terminal closes and <c>telnetd</c> closes the socket): the read ends
	/// with <see cref="DeviceReadException"/> the moment the close arrives, long before the read timeout, and the slot is free again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheServerDropsTheConnectionMidCommand_FailsAtOnceAndReleasesTheSlot()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabClient client = TelnetClient(lab, lab.LoginTarget(), options => options.ReadTimeout = TimeSpan.FromSeconds(60));

		// Act
		long start = Stopwatch.GetTimestamp();
		Task<CommandResult> running = client.Client.SendCommandAsync(client.Target, "sleep 50", cancellationToken: testToken);
		await lab.WaitForProcessAsync("sleep", present: true, testToken);
		_ = await lab.ExecAsync($"pkill -KILL -u {lab.User}", testToken);
		DeviceReadException dropped = await Assert.ThrowsAsync<DeviceReadException>(() => running);
		TimeSpan took = Stopwatch.GetElapsedTime(start);
		CommandResult afterwards = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.Contains("closed by the remote device", dropped.Message, StringComparison.Ordinal);
		Assert.InRange(took, TimeSpan.Zero, TimeSpan.FromSeconds(25));
		Assert.Equal("Linux", afterwards.Output);
	}

	#endregion

	#region Session transcript

	/// <summary>
	/// Verifies the login exchange itself through the session transcript: the server's greeting and prompts come through the codec without negotiation bytes (<c>0xFF</c> would show as <c>ÿ</c> when read as Latin-1 and as U+FFFD when read as UTF-8), the
	/// transcript shows the <c>login:</c> and <c>Password:</c> prompts, the password appears nowhere (not in the transcript, which holds what the device printed and the login does not echo it, and not in what
	/// the client logged), and the client warned once about the cleartext connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_CiscoIosTelnet_NegotiationNeverReachesTheOutput_AndThePasswordIsNowhere()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory sessionLogs = new();
		using LabClient client = TelnetClient(lab, lab.LoginTarget(), options => options.SessionLogDirectory = sessionLogs.Path);

		// Act
		CommandResult result = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);

		// Assert
		Assert.Equal("Linux", result.Output);
		string transcript = sessionLogs.ReadTranscriptText();
		Assert.Contains("login:", transcript, StringComparison.Ordinal);
		Assert.Contains("Password:", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain(lab.Password, transcript, StringComparison.Ordinal);
		Assert.DoesNotContain('ÿ', transcript);
		Assert.DoesNotContain('\uFFFD', transcript);
		Assert.DoesNotContain(lab.Password, string.Join('\n', client.Logs.Entries), StringComparison.Ordinal);
		string warning = Assert.Single(client.Logs.Entries, static entry => entry.StartsWith("[Warning]", StringComparison.Ordinal));
		Assert.Contains("over Telnet (cleartext", warning, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the generic Telnet driver against the raw shell (no login): it does no login and no session preparation, and a command still gets a clean answer from the real shell.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_GenericTelnet_TalksToTheRawShellWithoutLoggingIn()
	{
		// Arrange
		TelnetLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory sessionLogs = new();
		using LabClient client = TelnetClient(lab, lab.RawTarget(), options => options.SessionLogDirectory = sessionLogs.Path);

		// Act
		CommandResult kernel = await client.Client.SendCommandAsync(client.Target, "uname", cancellationToken: testToken);
		CommandResult lines = await client.Client.SendCommandAsync(client.Target, "printf 'x\\ny\\n'", cancellationToken: testToken);

		// Assert
		Assert.Equal("Linux", kernel.Output);
		Assert.Equal("x\ny", lines.Output);

		// The raw shell never asked for a login, so there was none to see in what the device printed.
		string transcript = sessionLogs.ReadTranscriptText();
		Assert.DoesNotContain("login:", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain("Password:", transcript, StringComparison.Ordinal);
	}

	#endregion

	/// <summary>Creates a client for the Telnet server: the account, the Telnet package with Telnet allowed (it is off by default), and timeouts that fail a hang quickly.</summary>
	private static LabClient TelnetClient(TelnetLab lab, DeviceTarget target, Action<NetTillerOptions>? configure = null) =>
		LabClient.CreateTelnet(
			target,
			options =>
			{
				options.Username = lab.User;
				options.Password = lab.Password;
				options.DeviceType = target.DeviceType;
				options.ConnectionTimeout = TimeSpan.FromSeconds(15);
				options.ReadTimeout = TimeSpan.FromSeconds(15);
				options.SessionAcquireTimeout = TimeSpan.FromSeconds(10);
				options.SessionCloseTimeout = TimeSpan.FromSeconds(5);
				configure?.Invoke(options);
			},
			static telnet => telnet.Allow = true);
}
