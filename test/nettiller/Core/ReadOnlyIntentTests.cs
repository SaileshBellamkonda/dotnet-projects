// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the declaration that a command only reads (<see cref="CommandOptions.Intent"/>): it changes whether a failure after the command was sent can be retried, and nothing else. It is never read by the write gate or a command
/// policy, and a value that is not the declaration counts as a command that may change the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadOnlyIntentTests
{
	private const string SLOW_PATTERN = "(?=a)(a+)+$";

	private static readonly CommandOptions _reads = new() { Intent = CommandIntent.ReadOnly };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static DeviceTarget Target => ClientRig.Target;

	private static bool IsRetriable(Exception? failure, Type type)
	{
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.IsType(type, classified);
		return classified.IsRetriable;
	}

	// A device that echoes the line and never shows a prompt again.
	private static void Silence(CandidateDevice device, string line) => _ = device.Transport.On(line + "\n", line + "\r\n");

	private static void CloseOn(ScriptedDeviceTransport transport, string line) => _ = transport.OnRegex("^" + line + "\n$", _ =>
	{
		transport.Close();
		return [];
	});

	private Task<DeviceSession> OpenAsync(CandidateDevice device, PlatformDescriptor? descriptor = null) => CandidateDescriptors.OpenAsync(descriptor ?? CandidateDescriptors.Base(), device, _time);

	private Task<DeviceSession> OpenGatedAsync(CandidateDevice device, ISessionWriteGate gate) =>
		TestSessions.OpenAsync(device.Transport, TestSessions.Options("candidate_test", _time, driverRegistry: DescriptorDriver.RegistryOf(CandidateDescriptors.Base()), writeGate: gate));

	private ClientRig NewRig(Action<ScriptedDeviceTransport>? configure = null, ICommandPolicy? policy = null)
	{
		FakeDeviceSessionFactory sessions = new(_ =>
		{
			CiscoIosScript device = new("router", startPrivileged: true);
			device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
			ScriptedDeviceTransport transport = device.Attach(_time);
			configure?.Invoke(transport);
			return transport;
		});
		return new ClientRig(static options => options.DeviceType = "cisco_ios", sessions: sessions, time: _time, policies: policy is null ? null : [policy]);
	}

	/// <summary>
	/// Verifies that a command that declares nothing may change the device, and that the declaration of a change is the zero value, which is what an input without it loads as.
	/// </summary>
	[Fact]
	public void Intent_ByDefault_IsMayChange()
	{
		// Act & Assert
		Assert.Equal(CommandIntent.MayChange, new CommandOptions().Intent);
		Assert.Equal(0, (int)CommandIntent.MayChange);
		Assert.Equal(1, (int)CommandIntent.ReadOnly);
	}

	/// <summary>
	/// Verifies that a read timeout of a command declared as reading stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ReadOnlyAndTheReplyTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "show clock");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", _reads, Token));

		// Assert
		Assert.True(IsRetriable(failure, typeof(DeviceReadTimeoutException)));
		Assert.False(session.HasSentChanges);
		Assert.True(session.HasSentCommands);
	}

	/// <summary>
	/// Verifies that a channel that closes after a command declared as reading stays retriable, for a command read to the prompt and for one read by time.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command is read by time and not to the prompt.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_ReadOnlyAndTheChannelCloses_StaysRetriable(bool readUntilQuiet)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		CloseOn(device.Transport, "show clock");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", _reads with { ReadUntilQuiet = readUntilQuiet, VerifyCommandEcho = true }, Token));

		// Assert
		Assert.True(IsRetriable(failure, typeof(DeviceReadException)));
		Assert.False(session.HasSentChanges);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time on the reply of a command declared as reading leaves the failure retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task SendCommandAsync_ReadOnlyAndAPatternRunsOutOfMatchTime_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Prompt = stock.Prompt with { PagerPattern = SLOW_PATTERN } });
		_ = device.Transport.On("show clock\n", "show clock\r\n" + new string('a', 40) + "!");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", _reads, Token));

		// Assert
		Assert.True(IsRetriable(failure, typeof(DeviceReadException)));
		Assert.IsType<RegexMatchTimeoutException>(failure!.InnerException);
	}

	/// <summary>
	/// Verifies that only the declaration itself counts: a value that is neither member leaves the command one that may change the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAnUndefinedIntent_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "show clock");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", new CommandOptions { Intent = (CommandIntent)2 }, Token));

		// Assert
		Assert.False(IsRetriable(failure, typeof(DeviceReadTimeoutException)));
		Assert.True(session.HasSentChanges);
	}

	/// <summary>
	/// Verifies that the declaration does not reach the write gate: a denied command that declares it only reads is still denied, nothing of it is written, and the gate is asked the same question as without the declaration.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ADeniedCommandDeclaredAsReading_IsStillDenied()
	{
		// Arrange
		CandidateDevice device = new(_time);
		DenyingGate gate = new("reload");
		await using DeviceSession session = await OpenGatedAsync(device, gate);

		// Act
		Exception? unmarked = await Record.ExceptionAsync(() => session.SendCommandAsync("reload", null, Token));
		Exception? marked = await Record.ExceptionAsync(() => session.SendCommandAsync("reload", _reads, Token));
		Exception? dryRun = await Record.ExceptionAsync(() => session.SendCommandAsync("reload", _reads with { DryRun = true }, Token));

		// Assert
		_ = Assert.IsType<DeviceUnsupportedException>(unmarked);
		_ = Assert.IsType<DeviceUnsupportedException>(marked);
		_ = Assert.IsType<DeviceUnsupportedException>(dryRun);
		Assert.DoesNotContain("reload\n", device.Transport.Writes);
		Assert.Equal(["Command:reload", "Command:reload", "Command:reload"], gate.Asked);
	}

	/// <summary>
	/// Verifies that the gate still reports that earlier commands ran after a command declared as reading: the declaration changes the retry class only.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_RefusedAfterACommandDeclaredAsReading_StillReportsThatCommandsRan()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenGatedAsync(device, new DenyingGate("reload"));
		_ = device.Transport.On("show clock\n", "show clock\r\n12:00\r\n" + device.Prompt);
		_ = await session.SendCommandAsync("show clock", _reads, Token);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", _reads, Token));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the declaration does not reach a command policy of the client: a command that the policy refuses is refused whatever it declares, before a session is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ACommandThatThePolicyRefusesDeclaredAsReading_IsStillRefused()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("test.denied") };
		bool opened = false;
		using ClientRig rig = NewRig(_ => opened = true, policy);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => rig.Client.SendCommandAsync(Target, "reload", _reads, Token));

		// Assert
		_ = Assert.IsType<DeviceUnsupportedException>(failure);
		Assert.Equal(["reload"], Assert.Single(policy.Evaluations).Commands);
		Assert.False(opened);
	}

	/// <summary>
	/// Verifies that a later command of a batch declared as reading that fails before its own write stays retriable: nothing that was sent may have changed the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_ReadOnlyAndALaterCommandFailsBeforeItsWrite_StaysRetriable()
	{
		// Arrange
		bool firstRan = false;
		using ClientRig rig = NewRig(transport =>
		{
			Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
			transport.Responder = data =>
			{
				if (firstRan && data == "\n")
				{
					transport.Close();
					return [];
				}

				firstRan |= data == "show clock\n";
				return inner(data);
			};
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => rig.Client.SendCommandsAsync(Target, ["show clock", "show version"], _reads, Token));

		// Assert
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.True(firstRan);
		Assert.True(classified.IsRetriable);
	}

	/// <summary>
	/// Verifies that an operation of the caller's own that fails after only commands declared as reading keeps the retriability and the impact of its failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenItFailsAfterACommandDeclaredAsReading_StaysRetriable()
	{
		// Arrange
		using ClientRig rig = NewRig();
		bool read = false;

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.ExecuteAsync<string>(
			Target,
			async (session, token) =>
			{
				_ = await session.SendCommandAsync("show clock", _reads, token);
				read = true;
				throw new DeviceConnectionException("The connection was lost.") { DeviceStateImpact = DeviceStateImpact.None };
			},
			Token));

		// Assert
		Assert.True(read);
		Assert.True(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	private sealed class DenyingGate(string denied) : ISessionWriteGate
	{
		public List<string> Asked { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Asked.AddRange(request.Writes.Select(write => $"{write.Kind}:{write.Text}"));
			return ValueTask.FromResult(request.Writes.Any(write => write.Text.StartsWith(denied, StringComparison.Ordinal)) ? CommandPolicyDecision.Deny("test.denied") : CommandPolicyDecision.Allow());
		}
	}
}
