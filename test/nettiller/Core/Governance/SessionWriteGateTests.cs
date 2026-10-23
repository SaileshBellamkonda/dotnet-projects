// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Guards;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the write gate at the session: every member of <see cref="DeviceSession"/> that hands the text of a caller to the device asks the gate before it writes (driven by the classification of the session, so a new member
/// fails until it is covered here), the text of the engine is never asked about, and a gate that fails closes the write instead of opening it.
/// </summary>
/// <remarks>
/// <para>
/// The strong form of the claim holds here and not for a client call: a refused write leaves <see cref="ScriptedDeviceTransport.Writes"/> exactly as it was when the session was opened, because the gate comes first, before the Enter
/// that finds the prompt. A client call enters enable mode before its body and logs out when it closes, so the tests of the client assert that none of the refused text is on the wire instead.
/// </para>
/// <para>
/// The class is split: <c>SessionWriteGateTests.Config.cs</c> holds the configuration send, <c>SessionWriteGateTests.Client.cs</c> the client and the container, and <c>SessionWriteGateTests.Verbs.cs</c> the verbs and the composition of several gates.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SessionWriteGateTests
{
	private const string DENIED_CODE = "gate.readonly";

	// The real-time bound of a test that waits for a call that a gate which hangs could hold: a call that is held fails the test at this bound instead of hanging it.
	private static readonly TimeSpan _hangBound = TimeSpan.FromSeconds(5);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>How a gated member of the session is called in the test of the denying gate.</summary>
	/// <param name="Run">Calls the member with arguments that a platform with a configuration mode accepts.</param>
	/// <param name="Kind">The kind of the write the gate must be asked about first.</param>
	/// <param name="Asked">Whether the member asks the gate with the arguments of <see cref="Run"/>; a retrieval with the default command writes the text of the engine and asks nothing.</param>
	private sealed record Invocation(Func<DeviceSession, CancellationToken, Task> Run, WriteKind Kind, bool Asked = true);

	/// <summary>The call of every member that the classification of the session names as gated, keyed by its signature.</summary>
	private static readonly Dictionary<string, Invocation> _invocations = new(StringComparer.Ordinal)
	{
		["WriteAsync(String, CancellationToken)"] = new((session, token) => session.WriteAsync("show clock\n", token), WriteKind.Raw),
		["SendCommandAsync(String, CommandOptions, CancellationToken)"] = new((session, token) => session.SendCommandAsync("reload", null, token), WriteKind.Command),
		["SendConfigAsync(IEnumerable<String>, ConfigOptions, CancellationToken)"] = new((session, token) => session.SendConfigAsync(["hostname lab1", "interface GigabitEthernet0/1"], null, token), WriteKind.ConfigLine),
		["EnterConfigModeAsync(String, CancellationToken)"] = new((session, token) => session.EnterConfigModeAsync("configure terminal", token), WriteKind.ConfigModeCommand),
		["GetConfigAsync(ConfigSource, CancellationToken)"] = new((session, token) => session.GetConfigAsync(ConfigSource.Running, token), WriteKind.Command, Asked: false),
		["GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"] = new((session, token) => session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config all" }, token), WriteKind.Command),
		["CommitAsync(String, CancellationToken)"] = new((session, token) => session.CommitAsync("ticket 42", token), WriteKind.Commit),
		["CommitAsync(String, TimeSpan?, CancellationToken)"] = new((session, token) => session.CommitAsync("ticket 42", TimeSpan.FromSeconds(5), token), WriteKind.Commit),
		["CommitAsync(CommitRequest, CancellationToken)"] = new((session, token) => session.CommitAsync(new CommitRequest { Comment = "ticket 42" }, token), WriteKind.Commit),
	};

	/// <summary>Gets the signature of every gated member of the session, as the classification lists them.</summary>
	/// <value>One row for each member classified as gated.</value>
	public static TheoryData<string> GatedMembers
	{
		get
		{
			TheoryData<string> members = [];
			foreach (string signature in DeviceSessionWriteClassificationGuardTests.SessionMembers.Where(static entry => entry.Value == DeviceSessionWriteClassificationGuardTests.SessionMemberClass.Gated).Select(static entry => entry.Key).Order(StringComparer.Ordinal))
			{
				members.Add(signature);
			}

			return members;
		}
	}

	/// <summary>A gate that records every request and answers with the function it was given; without one it allows everything.</summary>
	/// <param name="decide">Decides each request, or <see langword="null"/> to allow it.</param>
	private sealed class RecordingGate(Func<WriteGateRequest, CancellationToken, ValueTask<CommandPolicyDecision>>? decide = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate got, in order.</summary>
		public List<WriteGateRequest> Requests => _requests;

		/// <summary>Gets every text the gate was asked about, in order, across the requests.</summary>
		public IEnumerable<string> Texts => _requests.SelectMany(static request => request.Writes).Select(static write => write.Text);

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return decide is null ? ValueTask.FromResult(CommandPolicyDecision.Allow()) : decide(request, cancellationToken);
		}

		/// <summary>Creates a gate that denies every request with the given code.</summary>
		/// <param name="code">The reason code.</param>
		/// <returns>The gate.</returns>
		public static RecordingGate Denying(string code = DENIED_CODE) => new((_, _) => ValueTask.FromResult(CommandPolicyDecision.Deny(code)));

		/// <summary>Creates a gate that denies a request when one of its writes has the given text, and allows the rest.</summary>
		/// <param name="text">The text.</param>
		/// <returns>The gate.</returns>
		public static RecordingGate DenyingText(string text) =>
			new((request, _) => ValueTask.FromResult(request.Writes.Any(write => write.Text == text) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(ISessionWriteGate? gate, bool startPrivileged = true)
	{
		CiscoIosScript device = new("router", startPrivileged: startPrivileged);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, writeGate: gate));
		return (session, transport, device);
	}

	#region Every gated member asks the gate first

	/// <summary>
	/// Verifies, for every member that the classification of the session names as gated, that a denying gate is asked first and that the refusal writes nothing: the transport holds exactly what the open wrote, the shell state is
	/// still known, and the exception is a refusal with the reason code and no text. A member with no row here fails, so a new gated member cannot be added without being covered.
	/// </summary>
	/// <param name="signature">The signature of the member.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(GatedMembers))]
	public async Task GatedMember_UnderADenyingGate_IsRefusedBeforeAnythingIsWritten(string signature)
	{
		// Arrange
		if (!_invocations.TryGetValue(signature, out Invocation? invocation))
		{
			Assert.Fail($"The gated member '{signature}' has no call in this test: add one, so that a denying gate is shown to stop it.");
			return;
		}

		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["hostname lab1"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task Call() => invocation.Run(session, Ct);

		// Assert
		if (invocation.Asked)
		{
			DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(Call);
			Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
			WriteGateRequest request = Assert.Single(gate.Requests);
			Assert.Equal(invocation.Kind, request.Writes[0].Kind);

			// Only a commit that asks for more than its comment carries a detail: a write of any other kind leaves it empty.
			Assert.All(request.Writes.Where(static write => write.Kind != WriteKind.Commit), static write => Assert.Null(write.Commit));
			Assert.Equal(writesAfterOpen, transport.Writes.Count);
			Assert.True(session.IsShellStateKnown);
		}
		else
		{
			await Call();
			Assert.Empty(gate.Requests);
			Assert.True(transport.Writes.Count > writesAfterOpen);
		}
	}

	/// <summary>
	/// Verifies that the calls of this test are exactly the gated members of the classification, so that a call for a member that no longer exists is removed instead of passing for coverage.
	/// </summary>
	[Fact]
	public void TheCallsOfThisTest_AreExactlyTheGatedMembersOfTheClassification()
	{
		// Arrange
		string[] gated = [.. DeviceSessionWriteClassificationGuardTests.SessionMembers.Where(static entry => entry.Value == DeviceSessionWriteClassificationGuardTests.SessionMemberClass.Gated).Select(static entry => entry.Key).Order(StringComparer.Ordinal)];

		// Act
		string[] called = [.. _invocations.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(gated, called);
	}

	/// <summary>
	/// Verifies, against the same members, that the gate is no obstacle when it allows: each member writes and returns as it does for a session with no gate.
	/// </summary>
	[Fact]
	public async Task GatedMembers_UnderAnAllowingGate_WriteAsTheyDoWithoutOne()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		await session.WriteAsync("\r\n", Ct);
		CommandResult command = await session.SendCommandAsync("show clock", null, Ct);
		ConfigResult config = await session.SendConfigAsync(["hostname lab2"], null, Ct);

		// Assert
		Assert.Contains("12:00:00 UTC", command.Output, StringComparison.Ordinal);
		Assert.Equal(["hostname lab2"], device.AppliedConfig);
		Assert.False(config.Committed);
		Assert.Contains(transport.Writes, static write => write.StartsWith("show clock", StringComparison.Ordinal));
		Assert.Equal(["\r\n", "show clock", "hostname lab2", "hostname lab2"], gate.Texts);
		Assert.All(gate.Requests.SelectMany(static request => request.Writes), static write => Assert.Null(write.Commit));
	}

	#endregion

	#region What the gate is asked

	/// <summary>
	/// Verifies that the text a gate is asked about is the text the session writes without its terminator: the white space at the end of a command is gone, as the session removes it before it writes.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AsksAboutTheCommandWithoutTheWhiteSpaceAtItsEnd()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock \t ", null, Ct);

		// Assert
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Command, Text = "show clock" }, Assert.Single(request.Writes));
		Assert.Contains(session.AsTypedLine("show clock"), transport.Writes);
	}

	/// <summary>
	/// Verifies that a command that the caller asks to be sent as it is, without normalization, is asked about verbatim.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutNormalization_AsksAboutTheCommandVerbatim()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock \r\n", new CommandOptions { AppendEnter = false }, Ct);

		// Assert
		Assert.Equal(["show clock \r\n"], gate.Texts);
	}

	/// <summary>
	/// Verifies that the quiet-period variant of a command (<see cref="CommandOptions.ReadUntilQuiet"/>) is asked about like the other one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTiming_AsksAboutTheCommandAndIsRefusedBeforeItWrites()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct));

		// Assert
		Assert.Equal(["show clock"], gate.Texts);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that raw text is asked about exactly as it was passed, line terminator and all, as the kind <see cref="WriteKind.Raw"/>.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AsksAboutTheRawTextVerbatim()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		await session.WriteAsync("show clock \n", Ct);

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.Raw, Text = "show clock \n" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.Equal("show clock \n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the configuration-mode command the caller names is asked about as its own kind, and that the built-in command of the platform is not asked about at all.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_AsksOnlyAboutACommandOfTheCaller()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = await session.ExitConfigModeAsync(Ct);
		_ = await session.EnterConfigModeAsync("configure terminal ", Ct);

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a refused configuration-mode command leaves the device where it was.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheCommandIsRefused_DoesNotEnterConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(RecordingGate.Denying());
		await using DeviceSession scope = session;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.EnterConfigModeAsync("configure terminal", Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a commit is asked about with the comment as its text, and with an empty text when there is no comment.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_AsksAboutTheCommentAsTheTextOfTheCommit()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync("ticket 42", Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(new CommitRequest(), Ct));

		// Assert
		Assert.Equal(
			[new GatedWrite { Kind = WriteKind.Commit, Text = "ticket 42" }, new GatedWrite { Kind = WriteKind.Commit, Text = string.Empty }],
			gate.Requests.SelectMany(static request => request.Writes));
	}

	/// <summary>
	/// Verifies that a commit that a driver builds from the options of its platform is asked about like <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/>: the gate is asked first with the comment, and a
	/// refusal never runs the commit.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_UnderADenyingGate_NeverRunsTheCommit()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		bool ran = false;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitWithAsync(
			(_, _) =>
			{
				ran = true;
				return ValueTask.FromResult("committed");
			},
			"ticket 42",
			null,
			Ct));

		// Assert
		Assert.False(ran);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Commit, Text = "ticket 42" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the commit a driver builds runs when the gate allows it, and that a commit with no comment is asked about with an empty text.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_UnderAnAllowingGate_RunsTheCommit()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		string output = await session.CommitWithAsync(static (_, _) => ValueTask.FromResult("committed"), null, null, Ct);

		// Assert
		Assert.Equal("committed", output);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Commit, Text = string.Empty }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that the save runs when the gate allows it.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_UnderAnAllowingGate_Saves()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(new RecordingGate());
		await using DeviceSession scope = session;

		// Act
		_ = await session.SaveConfigAsync(null, null, null, Ct);

		// Assert
		Assert.Equal(1, device.SaveCount);
	}

	#endregion

	#region What the gate is not asked

	/// <summary>
	/// Verifies that the retrieval of a configuration with the command of the platform succeeds under a gate that denies everything, and that the gate is not asked: the text is the engine's.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithTheDefaultCommand_SucceedsUnderADenyingGateAndAsksNothing()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["hostname lab1"];

		// Act
		string configuration = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { ReadTimeout = TimeSpan.FromSeconds(30) }, Ct);

		// Assert
		Assert.Contains("hostname lab1", configuration, StringComparison.Ordinal);
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that a retrieval whose command the caller names is asked about as a command, with the text of that command.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithACommandOfTheCaller_AsksAboutThatCommand()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config all"] = ["hostname lab1"];

		// Act
		_ = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config all" }, Ct);

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.Command, Text = "show running-config all" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that the commands of a file transfer succeed under a gate that denies everything and that the gate is not asked: the caller of a transfer names a path, and the command is the engine's. The request of an upload is judged
	/// where it enters the client, as one write of its own kind, and the transfer tests of this class cover that.
	/// </summary>
	[Fact]
	public async Task FileTransferCommandSet_UnderADenyingGate_RunsItsCommandAndAsksNothing()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["dir flash:"] = ["Directory of flash:/"];

		// Act
		string output = await PlainCommandSet.Run(session, "dir flash:", null, Ct);

		// Assert
		Assert.Contains("Directory of flash:/", output, StringComparison.Ordinal);
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that a session built by hand over options that carry no gate enforces nothing, and that the option is unset by default.
	/// </summary>
	[Fact]
	public async Task ASessionBuiltByHandWithoutAGate_EnforcesNothing()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["reload"] = ["Proceed with reload?"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("reload", null, Ct);

		// Assert
		Assert.Null(session.Options.WriteGate);
		Assert.Contains("Proceed with reload?", result.Output, StringComparison.Ordinal);
		Assert.Contains(session.AsTypedLine("reload"), transport.Writes);
	}

	#endregion

	#region A gate that fails closes the write

	/// <summary>
	/// Verifies that a gate that throws (before it returns a task or in the task it returns) or answers nothing denies the write with the reason code <c>gate.failed</c>, that nothing is written, and that what the gate threw is neither
	/// in the message nor chained, because it may quote the command.
	/// </summary>
	/// <param name="failure">How the gate fails: <c>throws</c>, <c>faults</c> or <c>null</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("throws")]
	[InlineData("faults")]
	[InlineData("null")]
	public async Task AGateThatFails_DeniesTheWriteWithAFixedText(string failure)
	{
		// Arrange
		RecordingGate gate = new((_, _) => failure switch
		{
			"throws" => throw new InvalidOperationException("rule table broken for: reload"),
			"faults" => ValueTask.FromException<CommandPolicyDecision>(new InvalidOperationException("rule table broken for: reload")),
			_ => ValueTask.FromResult<CommandPolicyDecision>(null!),
		});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Contains("reason code: gate.failed", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("rule table", refusal.Message, StringComparison.Ordinal);
		Assert.Null(refusal.InnerException);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is not a denial: it reaches the caller as the cancellation it is, and nothing is written.
	/// </summary>
	[Fact]
	public async Task WhenTheCallerCancelsWhileTheGateIsAsked_TheCallerSeesACancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGate gate = new(
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return CommandPolicyDecision.Allow();
			});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("show clock", null, cancel.Token));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller ends the wait for a gate that never answers and ignores the token it was given: the caller is not held for as long as the gate hangs, the cancellation is not turned into a
	/// denial, nothing is written, and a failure of the abandoned gate that comes later is read and dropped. The wait of the test is bounded in real time, so that a gate that is waited for without bound fails the test
	/// instead of hanging it.
	/// </summary>
	[Fact]
	public async Task WhenTheGateIgnoresTheTokenAndNeverAnswers_TheCancellationOfTheCallerStillEndsTheCall()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<CommandPolicyDecision> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGate gate = new(
			(_, _) =>
			{
				_ = asked.TrySetResult();
				return new ValueTask<CommandPolicyDecision>(never.Task);
			});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;
		try
		{
			// Act
			Task<CommandResult> call = session.SendCommandAsync("show clock", null, cancel.Token);
			await asked.Task.WaitAsync(_hangBound, TimeProvider.System, Ct);
			await cancel.CancelAsync();

			// Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(_hangBound, TimeProvider.System, Ct));
			Assert.Equal(writesAfterOpen, transport.Writes.Count);
		}
		finally
		{
			// The abandoned gate fails late, and nobody waits for it any more: the failure is read and dropped, and it does not reach the caller or crash the process.
			_ = never.TrySetException(new InvalidOperationException("a late failure that quotes the command"));
		}
	}

	/// <summary>
	/// Verifies that a gate which cancels itself while the caller has not is a gate that failed: it denies instead of surfacing a cancellation nobody asked for.
	/// </summary>
	[Fact]
	public async Task WhenTheGateCancelsItselfAndTheCallerHasNot_TheWriteIsDenied()
	{
		// Arrange
		RecordingGate gate = new((_, _) => throw new OperationCanceledException());
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("show clock", null, Ct));

		// Assert
		Assert.Contains("reason code: gate.failed", refusal.Message, StringComparison.Ordinal);
	}

	#endregion

	#region A refusal leaves the session usable

	/// <summary>
	/// Verifies that a refused command is a clean refusal: the shell state stays known, a caller that reports the failure with <see cref="DeviceSession.NoteOperationFailure"/> (as the client does for every failure) does not poison
	/// the session, and the next command that the gate allows runs on the same session.
	/// </summary>
	[Fact]
	public async Task ARefusal_LeavesTheSessionUsableForTheNextCommand()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingText("reload");
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));
		session.NoteOperationFailure(refusal);
		CommandResult next = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.Contains("12:00:00 UTC", next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a refused raw write is reported to the session as a clean refusal too, although a raw call never judges the shell itself: the failure the client reports does not poison the session.
	/// </summary>
	[Fact]
	public async Task ARefusedRawWrite_ReportedToTheSession_DoesNotPoisonIt()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync(RecordingGate.Denying());
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.WriteAsync("reload\n", Ct));
		session.NoteOperationFailure(refusal);

		// Assert
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region The operation the gate is told about

	/// <summary>
	/// Verifies that a gate is told the device type of the session whether or not a client call is running, and that a session built by hand has no operation to tell about.
	/// </summary>
	[Fact]
	public async Task TheRequest_OfASessionWithNoOperation_HasTheDeviceTypeAndNoOperation()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal("cisco_ios", request.DeviceType);
		Assert.Null(request.Operation);
	}

	/// <summary>
	/// Verifies that the context of the operation the session is serving reaches the gate as the immutable context of the policies: the kind, the device, the credential domain and the actor.
	/// </summary>
	[Fact]
	public async Task TheRequest_OfASessionServingAnOperation_CarriesTheContextOfTheCall()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		OperationActor alice = new("alice", ["operator"]);
		DeviceOperationContext operation = new(DeviceOperationKind.Execute, "device.example.com", 22, "cisco_ios", "router-1", deviceKey: "router-1", credentialDomain: "lab", actor: alice);
		session.BeginOperation(operation);

		// Act
		_ = await session.SendCommandAsync("show clock", null, Ct);
		session.EndOperation(operation);

		// Assert
		PolicyContext context = Assert.IsType<PolicyContext>(Assert.Single(gate.Requests).Operation);
		Assert.Equal(DeviceOperationKind.Execute, context.Kind);
		Assert.Equal("device.example.com", context.Host);
		Assert.Equal("cisco_ios", context.DeviceType);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Same(alice, context.Actor);
	}

	/// <summary>
	/// Verifies that the list of writes a gate is handed is read-only, so a gate cannot change what the session is about to ask the next gate.
	/// </summary>
	[Fact]
	public async Task TheWritesOfARequest_AreReadOnly()
	{
		// Arrange
		IReadOnlyList<GatedWrite>? seen = null;
		RecordingGate gate = new(
			(request, _) =>
			{
				seen = request.Writes;
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			});
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.NotNull(seen);
		Assert.IsNotType<GatedWrite[]>(seen);
	}

	#endregion

	#region The time a gate takes is not the time of the command

	/// <summary>
	/// Verifies, on the fake clock, that the time a gate takes is excluded from the result of a command: the command starts after the gate has answered, and its duration is what the command took.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the quiet-period variant of the command is used.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_ExcludesTheTimeTheGateTook_FromTheResult(bool readUntilQuiet)
	{
		// Arrange
		TimeSpan gateTime = TimeSpan.FromSeconds(30);
		RecordingGate gate = new(
			(_, _) =>
			{
				_time.Advance(gateTime);
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			});
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		DateTimeOffset before = _time.GetUtcNow();

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = readUntilQuiet }, Ct);

		// Assert
		Assert.Equal(before + gateTime, result.StartedAt);
		Assert.True(result.Duration < gateTime, $"The duration {result.Duration} includes the {gateTime} the gate took.");
	}

	#endregion
}
