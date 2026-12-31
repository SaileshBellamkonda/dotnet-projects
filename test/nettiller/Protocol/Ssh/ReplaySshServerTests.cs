// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The replay SSH server of the test kit against a real client of the SSH transport package: an in-process server whose shell answers from a recorded transcript, so a session over a real connection reads what the recording says the device sent.
/// The class also pins the seam of the scripted server that the replay server is built on (a server over transports, the devices of a server that has a simulator).
/// </summary>
/// <remarks>
/// Every recording in this class is built by hand from literal text in <see cref="MiniSession"/>; none of it was recorded from a device, and no test here claims that a recorded fixture replays. No driver is involved: the tests write and read the transport the way the engine does, so they pin
/// the bytes the server delivers, when it delivers them, and what it does with a write the recording does not expect. The server runs in real time over loopback, every wait is bounded, and the recorded delays run on the manual clock of the shell and cost no real time.
/// </remarks>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ReplaySshServerTests
{
	// The longest a test may take before it is failed instead of hung.
	private const int HANG_GUARD = 120_000;

	private const string PROMPT = "router$ ";

	private static readonly TimeSpan _step = TimeSpan.FromSeconds(10);

	private static TranscriptEntry Read(double seconds, string text) => new(TimeSpan.FromSeconds(seconds), TranscriptDirection.Read, text);

	private static TranscriptEntry Write(double seconds, string text) => new(TimeSpan.FromSeconds(seconds), TranscriptDirection.Write, text);

	private static SessionRecording Build(IReadOnlyList<TranscriptEntry> entries) =>
		new()
		{
			Session = new TranscriptSessionInfo { SessionId = Guid.Parse("5b1d9c0e-3f6a-4e55-9a41-0d2c7f8e6b13"), DeviceType = "linux" },
			Entries = entries,
		};

	// A session made up for these tests: the device greets, answers two commands and the logout, and the session closes.
	private static SessionRecording MiniSession() =>
		Build(
		[
			Read(0, "Welcome to the hand-built device\r\nrouter$ "),
			Write(1, "show version\n"),
			Read(1.2, "show version\r\nVersion 1.2.3\r\nrouter$ "),
			Write(2, "show clock\n"),
			Read(2.5, "show clock\r\n12:00:00\r\nrouter$ "),
			Write(3, "exit\n"),
			Read(3.1, "exit\r\n"),
			new TranscriptEntry(TimeSpan.FromSeconds(3.2), TranscriptDirection.Close, null),
		]);

	// A session in which the device takes the given number of seconds to answer the one command.
	private static SessionRecording SlowSession(double answerAfterSeconds) =>
		Build(
		[
			Read(0, PROMPT),
			Write(1, "show tech\n"),
			Read(1 + answerAfterSeconds, "show tech\r\nlots of text\r\nrouter$ "),
		]);

	/// <summary>
	/// Verifies that a real session over the replay server reads what the recording says the device sent, command by command: the greeting before the first write, and after each command the echo, the output and the prompt of that command and nothing of the next. The text is compared
	/// with literals written apart from the recording, so a server that drops, reorders or alters a read is caught.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Session_OverTheReplayServer_ReadsWhatTheRecordingSaysTheDeviceSent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);

		// Act
		string greeting = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("show version\n", ct);
		string version = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("show clock\n", ct);
		string clock = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Assert
		Assert.Equal("Welcome to the hand-built device\r\nrouter$ ", greeting);
		Assert.Equal("show version\r\nVersion 1.2.3\r\nrouter$ ", version);
		Assert.Equal("show clock\r\n12:00:00\r\nrouter$ ", clock);
	}

	/// <summary>
	/// Verifies that a session that repeats the whole recording to its end, the logout included, reads the answer to every write, the echo of the logout as the last text of the device.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Session_ThatRepeatsTheWholeRecording_ReadsTheEchoOfTheLogout()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);

		// Act
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("show version\n", ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("show clock\n", ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("exit\n", ct);
		string logout = await SshHarness.ReadUntilAsync(transport, "exit\r\n", _step, ct);

		// Assert
		Assert.Equal("exit\r\n", logout);
	}

	/// <summary>
	/// Verifies that an answer the recording delayed by much more than the default window of the scripted server is still delivered: the server runs the manual clock of the shell far enough to reach it, so the session does not wait for its own read timeout.
	/// A server that keeps the default window of two seconds leaves the answer undelivered, because the clock only moves when a line arrives.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Session_WhenTheRecordingDelayedTheAnswerByNinetySeconds_ReceivesTheAnswer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(SlowSession(90), cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Act
		await transport.WriteAsync("show tech\n", ct);
		string answer = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Assert
		Assert.Equal("show tech\r\nlots of text\r\nrouter$ ", answer);
	}

	/// <summary>
	/// Verifies the window the server gives the shell to run the recorded delays: the longest recorded delay of an answer (counted from the write that released it) plus one second, never less than the two seconds of the scripted server and never more than fifteen minutes.
	/// The expected values are literals.
	/// </summary>
	/// <param name="delaySeconds">The recorded delay of the answer, in seconds.</param>
	/// <param name="expectedSeconds">The expected window, in seconds.</param>
	[Theory]
	[InlineData(0.2, 2)]
	[InlineData(1.5, 2.5)]
	[InlineData(90, 91)]
	[InlineData(7200, 900)]
	public void WindowFor_ADelayedAnswer_IsTheDelayPlusOneSecondWithinTheBounds(double delaySeconds, double expectedSeconds)
	{
		// Arrange
		SessionRecording recording = SlowSession(delaySeconds);

		// Act
		TimeSpan window = ReplaySshServer.WindowFor(recording);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), window);
	}

	/// <summary>Verifies that a greeting the device delays counts as a delay too: it is counted from the start of the session, as the replay transport counts it.</summary>
	[Fact]
	public void WindowFor_ADelayedGreeting_IsTheDelayPlusOneSecond()
	{
		// Arrange
		SessionRecording recording = Build([Read(30, PROMPT), Write(31, "show tech\n"), Read(31.1, "show tech\r\n" + PROMPT)]);

		// Act
		TimeSpan window = ReplaySshServer.WindowFor(recording);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(31), window);
	}

	/// <summary>
	/// Verifies that a line the recording does not expect ends the channel and is recorded as a mismatch, and that it is not an error of the server: the client sees the channel end, the server holds the diff of the line (the expected and the written line, and where they differ), and the
	/// diff is not sent over the wire, since the text of a server is not something a client may be told.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Session_ThatWritesALineTheRecordingDoesNotExpect_EndsTheChannelWithTheDiffRecordedAtTheServer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);
		await transport.WriteAsync("show version\n", ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Act
		await transport.WriteAsync("show interfaces\n", ct);
		string rest = await ScriptedConnections.ReadToEndAsync(transport, _step, ct);
		bool ended = SpinWait.SpinUntil(() => !transport.IsAlive, _step);
		await transport.DisposeAsync();
		await replay.DisposeAsync();

		// Assert
		Assert.True(ended);
		Assert.Equal(string.Empty, rest);
		Assert.Equal(["Replay mismatch (tolerant mode); writes accepted so far: 1.\n- expected: show clock\n+ actual:   show interfaces\n  first difference at line 2, column 6"], replay.Mismatches);
		Assert.Empty(replay.Server.Errors);
	}

	/// <summary>
	/// Verifies that the diff of a mismatch holds no secret: a line that carries a secret the server was told about, a secret named by the caller or the password of one of the accounts of the server, is shown with the mask in its place, so the text of a refused write can be logged.
	/// The secret is written in a line that no rule for the secrets of a configuration would mask, so only the secrets of the server can hide it.
	/// </summary>
	/// <param name="secret">The secret the client writes.</param>
	/// <param name="named"><see langword="true"/> when the caller names the secret; <see langword="false"/> when it is the password of the account of the server.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData("token-ABC123", true)]
	[InlineData("l0gin", false)]
	public async Task Mismatch_OnALineThatCarriesASecretOfTheServer_ShowsTheMaskInsteadOfTheSecret(string secret, bool named)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), secrets: named ? [secret] : null, cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Act
		await transport.WriteAsync("echo " + secret + "\n", ct);
		_ = await ScriptedConnections.ReadToEndAsync(transport, _step, ct);
		bool ended = SpinWait.SpinUntil(() => !transport.IsAlive, _step);
		await transport.DisposeAsync();
		await replay.DisposeAsync();

		// Assert
		Assert.True(ended);
		string diff = Assert.Single(replay.Mismatches);
		Assert.DoesNotContain(secret, diff, StringComparison.Ordinal);
		Assert.Contains("+ actual:   echo ********\n", diff, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the mode decides what counts as the same line: a line with a run of spaces in place of one is the recorded line in tolerant mode and a mismatch in strict mode.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="accepted">Whether the line is answered.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(ReplayMode.Tolerant, true)]
	[InlineData(ReplayMode.Strict, false)]
	public async Task Mode_DecidesWhetherARunOfSpacesIsTheRecordedLine(ReplayMode mode, bool accepted)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), mode, cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Act
		await transport.WriteAsync("show  version\n", ct);
		string answer = accepted
			? await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct)
			: await ScriptedConnections.ReadToEndAsync(transport, _step, ct);
		bool ended = SpinWait.SpinUntil(() => !transport.IsAlive, accepted ? TimeSpan.FromMilliseconds(500) : _step);
		await transport.DisposeAsync();
		await replay.DisposeAsync();

		// Assert
		Assert.Equal(accepted ? "show version\r\nVersion 1.2.3\r\nrouter$ " : string.Empty, answer);
		Assert.Equal(!accepted, ended);
		Assert.Equal(accepted ? 0 : 1, replay.Mismatches.Count);
	}

	/// <summary>
	/// Verifies that every connection replays the recording from its start and that a mismatch ends only its own connection: the second connection is greeted with the greeting and answers the first command, after the first one was refused.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task EachConnection_ReplaysTheRecordingFromTheStart_AndAMismatchEndsOnlyItsOwn()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		await using SshShellTransport first = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(first, PROMPT, _step, ct);
		await first.WriteAsync("reload\n", ct);
		_ = await ScriptedConnections.ReadToEndAsync(first, _step, ct);

		// Act
		await using SshShellTransport second = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		string greeting = await SshHarness.ReadUntilAsync(second, PROMPT, _step, ct);
		await second.WriteAsync("show version\n", ct);
		string version = await SshHarness.ReadUntilAsync(second, PROMPT, _step, ct);

		// Assert
		Assert.Equal("Welcome to the hand-built device\r\nrouter$ ", greeting);
		Assert.Equal("show version\r\nVersion 1.2.3\r\nrouter$ ", version);
		Assert.Single(replay.Mismatches);
	}

	/// <summary>
	/// Verifies that two lines written in one go that the recording does not expect end the channel once: the pump stops at the first refusal, so the second line is not written to the transport, and the server holds one diff for the connection.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Session_ThatWritesTwoUnexpectedLinesInOneWrite_EndsTheChannelWithOneMismatch()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(replay.Server, ct);
		_ = await SshHarness.ReadUntilAsync(transport, PROMPT, _step, ct);

		// Act
		await transport.WriteAsync("reload\nreboot\n", ct);
		_ = await ScriptedConnections.ReadToEndAsync(transport, _step, ct);
		bool ended = SpinWait.SpinUntil(() => !transport.IsAlive, _step);
		await transport.DisposeAsync();
		await replay.DisposeAsync();

		// Assert
		Assert.True(ended);
		_ = Assert.Single(replay.Mismatches);
	}

	/// <summary>
	/// Verifies that a delay is counted from the write that precedes the read, whichever write that is: the answer to the second command comes sixty seconds after that command, not sixty-nine after the first one, so the window is sixty-one seconds.
	/// </summary>
	[Fact]
	public void WindowFor_ADelayAfterALaterWrite_IsCountedFromThatWrite()
	{
		// Arrange
		SessionRecording recording = Build([Read(0, PROMPT), Write(1, "a\n"), Read(1.1, "a\r\n" + PROMPT), Write(10, "b\n"), Read(70, "b\r\n" + PROMPT)]);

		// Act
		TimeSpan window = ReplaySshServer.WindowFor(recording);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(61), window);
	}

	/// <summary>
	/// Verifies the window the server runs: the window the options ask for, raised to what the recording needs when that is more, never lowered. The recording needs six seconds (a five second delay and the margin).
	/// </summary>
	/// <param name="callerSeconds">The window of the options, in seconds.</param>
	/// <param name="expectedSeconds">The window of the server, in seconds.</param>
	[Theory]
	[InlineData(2, 6)]
	[InlineData(3, 6)]
	[InlineData(6, 6)]
	[InlineData(20, 20)]
	public async Task Window_IsTheLargerOfTheWindowOfTheOptionsAndWhatTheRecordingNeeds(double callerSeconds, double expectedSeconds)
	{
		// Arrange
		ScriptedServerOptions options = new() { DelayedOutputWindow = TimeSpan.FromSeconds(callerSeconds) };

		// Act
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(SlowSession(5), options: options, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), replay.Window);
	}

	/// <summary>
	/// Verifies that a recording that cannot be replayed is refused when the server is made, with the fixed message of the replay transport, and not when a client connects: no server is started, so no port is claimed.
	/// The servers that start while the server starts are counted with the hook of the scripted server.
	/// </summary>
	[Fact]
	public async Task Constructor_WithARecordingThatCannotBeReplayed_ThrowsBeforeTheServerStarts()
	{
		// Arrange
		SessionRecording empty = Build([]);
		ConcurrentQueue<ScriptedSshServer> started = new();
		Action<ScriptedSshServer>? previous = ScriptedSshServer.Created;
		ScriptedSshServer.Created = started.Enqueue;
		InvalidDataException refused;

		// Act
		try
		{
			refused = await Assert.ThrowsAsync<InvalidDataException>(() => ReplaySshServer.StartAsync(empty, cancellationToken: TestContext.Current.CancellationToken));
		}
		finally
		{
			ScriptedSshServer.Created = previous;
		}

		// Assert
		Assert.Equal("The recording holds no entry, so there is nothing to replay.", refused.Message);
		Assert.Empty(started);
	}

	/// <summary>Verifies that a server over transports refuses a missing factory, and names it.</summary>
	[Fact]
	public async Task Over_WithoutATransportFactory_ThrowsForTheFactory()
	{
		// Act
		ArgumentNullException refused = await Assert.ThrowsAsync<ArgumentNullException>(() => ScriptedSshServer.OverAsync(null!, cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("transportFactory", refused.ParamName);
	}

	/// <summary>Verifies that disposing the replay server stops the listener, so that nothing accepts a connection on its port, and that it may be disposed again.</summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Dispose_StopsTheListener_AndMayBeCalledAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		ReplaySshServer replay = await ReplaySshServer.StartAsync(MiniSession(), cancellationToken: ct);
		int port = replay.Server.Port;

		// Act
		await replay.DisposeAsync();
		await replay.DisposeAsync();
		using TcpClient client = new();
		SocketException refused = await Assert.ThrowsAsync<SocketException>(async () => await client.ConnectAsync(IPAddress.Loopback, port, ct));

		// Assert
		Assert.Equal(SocketError.ConnectionRefused, refused.SocketErrorCode);
	}

	/// <summary>
	/// Verifies that a server that has a simulator already holds the simulated device of a shell when the callback of the opened shell runs, so a test that reads the devices at that moment finds it: the device is made before the shell starts, not by the pump that starts after it.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Server_WithASimulator_HoldsTheDeviceWhenTheShellOpens()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For("linux").StartServerAsync(cancellationToken: ct);
		int devicesWhenTheShellOpened = -1;
		server.ShellOpened = _ => devicesWhenTheShellOpened = server.Devices.Count;

		// Act
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, ct);

		// Assert
		Assert.Equal(1, Volatile.Read(ref devicesWhenTheShellOpened));
	}
}
