// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The gate as the client and the container carry it: every session the client opens has the gate of its container, so one-shot calls, caller-defined operations, leased sessions and pooled sessions are all governed.</content>
public sealed partial class SessionWriteGateTests
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static DeviceTarget Target => ClientRig.Target;

	private static void Pooled(NetTillerOptions options)
	{
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
		options.MaxConcurrentSessionsPerDevice = 2;
	}

	/// <summary>
	/// Verifies that a one-shot command is refused by a denying gate and that none of its text reaches the device (a client call may still write the Enter of the open and the logout, which are the engine's), and that the gate is
	/// told which call the session serves.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_UnderADenyingGate_NoTextOfTheCommandReachesTheDevice()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using ClientRig rig = new(writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
		PolicyContext context = Assert.IsType<PolicyContext>(Assert.Single(gate.Requests).Operation);
		Assert.Equal(DeviceOperationKind.SendCommand, context.Kind);
		Assert.Equal(ClientRig.HOST, context.Host);
		Assert.Equal("linux", context.DeviceType);
	}

	/// <summary>
	/// Verifies that a caller-defined operation is governed too: the commands it sends on its session are refused, and the gate is told that the call is an <see cref="DeviceOperationKind.Execute"/>, with the actor of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_UnderADenyingGate_RefusesTheCommandsOfTheOperation()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using ClientRig rig = new(writeGate: gate);
		OperationActor alice = new("alice", ["operator"]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.ExecuteAsync(Target with { Actor = alice }, (session, token) => session.SendCommandAsync("uname -r", null, token), Ct));

		// Assert
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
		PolicyContext context = Assert.IsType<PolicyContext>(Assert.Single(gate.Requests).Operation);
		Assert.Equal(DeviceOperationKind.Execute, context.Kind);
		Assert.Same(alice, context.Actor);
	}

	/// <summary>
	/// Verifies that a session that a caller holds (<c>OpenAsync</c>) is governed: the commands the caller sends on it are refused, and the gate is told the operation that opened it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_UnderADenyingGate_RefusesTheCommandsOfTheLease()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using ClientRig rig = new(writeGate: gate);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("uname -r", null, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(DeviceOperationKind.Open, Assert.IsType<PolicyContext>(Assert.Single(gate.Requests).Operation).Kind);
	}

	/// <summary>
	/// Verifies that a client with a session pool goes on after a refusal that wrote nothing: the refused call fails with the refusal, none of its text reaches the device, and the next command that the gate allows runs on the
	/// same session. A refusal is not a failure of the session, so it costs no new login (a stream of refused commands must not become a stream of connects, which a connection guard would count).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAClientWithAPool_AfterARefusal_RunsTheNextCommandOnTheSameSession()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingText("reload");
		using ClientRig rig = new(Pooled, writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.All(rig.Transports.Transports, static transport => Assert.DoesNotContain(transport.Writes, static write => write.Contains("reload", StringComparison.Ordinal)));
		Assert.Single(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a client with a session pool keeps the session when the gate refuses a later command of a batch, after earlier commands ran: the refusal reports that the device may have changed, but the commands that ran ended
	/// at their prompt and the refused one wrote nothing, so the next command runs on the same session and costs no new login.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_OnAClientWithAPool_AfterARefusalOfALaterCommand_RunsTheNextCommandOnTheSameSession()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingText("reload");
		using ClientRig rig = new(Pooled, writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "reload"], cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.All(rig.Transports.Transports, static transport => Assert.DoesNotContain(transport.Writes, static write => write.Contains("reload", StringComparison.Ordinal)));
		Assert.Single(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a pooled session does not carry the commands that it ran for one call into the next: after a call that ran commands and ended well, the same session serves a call whose first command the gate refuses, and the refusal
	/// reports <see cref="DeviceStateImpact.None"/> and the text of a write that nothing of was written, because no command of this call ran. The note belongs to the call that the session serves, and the session is reused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAReusedPooledSession_AfterACallThatRanCommands_ReportsNoneForARefusedFirstCommand()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingText("reload");
		using ClientRig rig = new(Pooled, writeGate: gate);
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Contains("None of its text was written", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("had already run", refusal.Message, StringComparison.Ordinal);
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Single(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a pooled session that was kept after a refusal of a later command does not report the commands of that call for the next one: the refusal of the first command of the call that follows reports
	/// <see cref="DeviceStateImpact.None"/>, on the same session, so the note is reset when a call begins on the session and not when it ends.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_OnAReusedPooledSession_AfterARefusalOfALaterCommand_ReportsNoneForARefusedFirstCommand()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingText("reload");
		using ClientRig rig = new(Pooled, writeGate: gate);
		DeviceUnsupportedException earlier = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "reload"], cancellationToken: Ct));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["reload", "uname -r"], cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, earlier.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.DoesNotContain("had already run", refusal.Message, StringComparison.Ordinal);
		Assert.Single(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a client with a session pool keeps the session when the gate refuses a line that only looks like a commit, on a platform whose candidate the engine drops when it leaves the mode: the line was never written, so it
	/// committed nothing, the refusal reports that the device is untouched, and the next call runs on the same session at no new login. Read by its text as the commit it looks like, the same refusal would not be known to leave the device
	/// untouched, and the session would be closed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_OnAClientWithAPool_AfterARefusalOfACommitLookingLine_RunsTheNextCallOnTheSameSession()
	{
		// Arrange
		// The whole list holds more than one write and is allowed: the last guard asks about the line alone, which is what a gate that judges by its text would refuse first.
		RecordingGate gate = new(static (request, _) => ValueTask.FromResult(request.Writes.Count == 1 && request.Writes[0].Text == "commit" ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
		XrScript device = new();
		FakeDeviceSessionFactory sessions = new(_ => device.Attach(_time));
		using ClientRig rig = new(static options => { Pooled(options); options.DeviceType = "cisco_xr"; }, sessions: sessions, time: _time, writeGate: gate);
		ConfigOptions commitAfter = new() { CommitAfter = true };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["hostname lab1", "commit"], commitAfter, Ct));
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["hostname lab2"], commitAfter, Ct);

		// Assert
		_ = Assert.Single(sessions.Transports);
		Assert.True(result.Committed);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a client with a session pool still closes the session when a later command of a batch fails with an unsupported-operation failure that the gate did not refuse, after earlier commands ran: only a failure that the
	/// gate recorded as a denial leaves the session fit to keep, and the commands that ran do not make any other failure one. The next command runs on a new session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_OnAClientWithAPool_WhenALaterCommandFailsWithoutARefusal_ClosesTheSession()
	{
		// Arrange
		FakeDeviceSessionFactory sessions = new(_ => LinuxThatCannotSend("uname -a"));
		using ClientRig rig = new(Pooled, sessions: sessions, time: _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "uname -a"], cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Equal(2, sessions.Transports.Count);
	}

	// A scripted Linux device whose channel reports an unsupported operation when it is asked to write the given text: a failure that is the type of a refusal and that no gate decided.
	private ScriptedDeviceTransport LinuxThatCannotSend(string text)
	{
		LinuxShellScript shell = new();
		shell.Outputs["uname -r"] = ["6.8.0-generic"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? answer = transport.Responder;
		transport.Responder = data => data.StartsWith(text, StringComparison.Ordinal) ? throw new DeviceUnsupportedException("The scripted channel cannot send this text.") : answer?.Invoke(data);
		return transport;
	}

	/// <summary>
	/// Verifies that a refusal of the whole configuration list, before a line is written, keeps the pooled session too: the device is untouched, and the session is where it was.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_OnAClientWithAPool_AfterARefusalOfTheWholeList_RunsTheNextCommandOnTheSameSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeDeviceSessionFactory sessions = new(_ => NewIos(time));
		RecordingGate gate = RecordingGate.DenyingText("interface GigabitEthernet0/1");
		using ClientRig rig = new(PooledIos, sessions: sessions, time: time, writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, _lines, cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
		Assert.Single(sessions.Transports);
		Assert.False(sessions.Transports[0].Disposed);
	}

	/// <summary>
	/// Verifies that a pooled session is not kept after a refusal that came after lines were written (the last guard refused a later line): the device was changed, so the session is closed and the next call logs in again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_OnAClientWithAPool_AfterARefusalOfALaterLine_ClosesTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeDeviceSessionFactory sessions = new(_ => NewIos(time));
		RecordingGate gate = new((request, _) => ValueTask.FromResult(request.Writes.Count == 1 && request.Writes[0].Text == "interface GigabitEthernet0/1" ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
		using ClientRig rig = new(PooledIos, sessions: sessions, time: time, writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, _lines, cancellationToken: Ct));
		CommandResult result = await rig.Client.SendCommandAsync(Target, "show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
		Assert.Equal(2, sessions.Transports.Count);
		Assert.True(sessions.Transports[0].Disposed);
	}

	private static void PooledIos(NetTillerOptions options)
	{
		Pooled(options);
		options.DeviceType = "cisco_ios";
	}

	private static ScriptedDeviceTransport NewIos(ManualTimeProvider time)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		return device.Attach(time);
	}

	/// <summary>
	/// Verifies that the gates the container holds reach the sessions of a client that the container builds (not only the ones a test builds by hand): with two gates registered by the verb, both are asked in registration order,
	/// the second one denies, and nothing of the command reaches the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AClientFromTheContainer_GivesTheRegisteredGatesToItsSessions()
	{
		// Arrange
		List<string> order = [];
		FirstOrderedGate first = new(order, allow: true);
		SecondOrderedGate second = new(order, allow: false);
		ScriptedTransportFactory transports = new(TestProtocols.SSH, _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services
			.AddNetTillerWithDefaultDrivers(
				static options =>
				{
					options.DeviceType = "linux";
					options.Username = "netops";
					options.Password = TestSessions.PASSWORD;
					options.SessionAcquireTimeout = TimeSpan.Zero;
				})
			.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports)
			.ConfigureGovernance(governance => governance.AddSessionWriteGate(first).AddSessionWriteGate(second));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("reason code: second.denied", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(["first", "second"], order);
		Assert.DoesNotContain(Assert.Single(transports.Transports).Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	// Two types, because a gate is registered once by type: two instances of one type are one gate.
	private abstract class OrderedGate(string name, List<string> order, bool allow) : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			order.Add(name);
			return ValueTask.FromResult(allow ? CommandPolicyDecision.Allow() : CommandPolicyDecision.Deny("second.denied"));
		}
	}

	private sealed class FirstOrderedGate(List<string> order, bool allow) : OrderedGate("first", order, allow);

	private sealed class SecondOrderedGate(List<string> order, bool allow) : OrderedGate("second", order, allow);

	/// <summary>
	/// Verifies that a container with no gate leaves the sessions ungoverned: the same call runs and returns its output.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AClientWithNoGate_RunsTheCommand()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
	}
}
