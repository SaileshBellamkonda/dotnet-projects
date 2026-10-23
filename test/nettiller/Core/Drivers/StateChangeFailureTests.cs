// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a failure says once something that changes the device was sent (a configuration line, a commit, a save): it is not retriable and it never says that nothing was sent. A failure before that, and a failure of a
/// read that changes nothing, stay as retriable as their type says.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateChangeFailureTests
{
	private const string HOST_DRIVER = "host_driver";

	private static readonly string _slowText = new string('a', 40) + "!";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static void AssertFinal(Exception? failure, Type type)
	{
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.IsType(type, classified);
		Assert.False(classified.IsRetriable);
		Assert.NotEqual(DeviceStateImpact.None, classified.DeviceStateImpact);
	}

	private static void AssertRetriable(Exception? failure, Type type)
	{
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.IsType(type, classified);
		Assert.True(classified.IsRetriable);
	}

	// A device that echoes the line and never shows a prompt again.
	private static void Silence(CandidateDevice device, string line) => _ = device.Transport.On(line + "\n", line + "\r\n");

	private Task<DeviceSession> OpenAsync(CandidateDevice device, PlatformDescriptor? descriptor = null) => CandidateDescriptors.OpenAsync(descriptor ?? CandidateDescriptors.Base(), device, _time);

	private async Task<DeviceSession> OpenHostAsync(CandidateDevice device, HostDriver driver)
	{
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().Add(HOST_DRIVER, () => driver).Build();
		return await TestSessions.OpenAsync(device.Transport, TestSessions.Options(HOST_DRIVER, _time, driverRegistry: registry));
	}

	#region Configuration lines

	/// <summary>
	/// Verifies that a read timeout on the reply of a configuration line is not retriable: the line is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheReplyOfTheFirstOfTwoLinesTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "set x");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x", "set y"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a channel that closes after a configuration line was written is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheChannelClosesAfterALine_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^set x\n$", _ =>
		{
			device.Transport.Close();
			return [new ScriptChunk("set x\r\n")];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a write of a configuration line that fails is not retriable: the line may have reached the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheWriteOfALineFails_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^set y\n$", static _ => throw new DeviceConnectionException("The connection was lost."));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x", "set y"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceConnectionException));
	}

	/// <summary>
	/// Verifies that a prompt that is not found again after a configuration line is not retriable and does not report that nothing was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenThePromptIsLostAfterALine_IsNotRetriableAndNeverReportsNone()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Prompt = stock.Prompt with { ContextSwitchPattern = "^edit " } });
		bool lineSent = false;
		_ = device.Transport.OnRegex("^edit x\n$", _ =>
		{
			lineSent = true;
			return [new ScriptChunk("edit x\r\n" + device.Prompt)];
		});
		_ = device.Transport.OnRegex("^\n$", _ => lineSent ? [] : [new ScriptChunk("\r\n" + device.Prompt)]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["edit x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DevicePromptNotFoundException));
	}

	/// <summary>
	/// Verifies that a configuration set whose replies exceed the output limit is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLinesExceedTheOutputLimit_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "candidate_test",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = DescriptorDriver.RegistryOf(CandidateDescriptors.Base()),
			Transport = TransportDescriptor.ForSshLike(),
			MaxBufferedOutputLength = 2048,
		};
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);
		_ = device.Transport.On("set x\n", "set x\r\n" + new string('y', 4096) + "\r\n" + "dev(cfg)#");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceOutputLimitExceededException));
	}

	/// <summary>
	/// Verifies that a failure to leave configuration mode after the lines is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenLeavingConfigurationModeFailsAfterTheLines_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Commit = new CommitSpec { Model = CommitModel.Immediate }, Save = null });
		_ = device.Transport.On("exit\n", "exit\r\ndev(cfg)#");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], null, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceModeException));
	}

	/// <summary>
	/// Verifies that a driver of the host's own that refuses its save after the lines does not report that nothing was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAHostDriverRefusesItsSaveAfterTheLines_NeverReportsNone()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { Save = static (_, _) => throw new DeviceUnsupportedException("This driver cannot save.") };
		await using DeviceSession session = await OpenHostAsync(device, driver);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Token));

		// Assert
		DeviceCommitOutcomeUnknownException later = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.True(later.CommitConfirmed);
		Assert.Equal(DeviceStateImpact.Changed, later.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a driver of the host's own that refuses its save in a send without a commit, after the lines were written, does not report that nothing was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAHostDriverRefusesItsSaveWithoutACommit_NeverReportsNone()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new(CandidateDescriptors.Base() with { Commit = new CommitSpec { Model = CommitModel.Immediate } }) { Save = static (_, _) => throw new DeviceUnsupportedException("This driver cannot save.") };
		await using DeviceSession session = await OpenHostAsync(device, driver);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { SaveAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceUnsupportedException));
		Assert.Equal(DeviceStateImpact.Unknown, ((DeviceUnsupportedException)failure!).DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a rejection that leaves nothing on the device keeps its impact: the device itself said what it holds.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceRejectsTheFirstLine_ReportsThatTheDeviceHoldsNothing()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", device.Attach(_time), _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = "% Invalid" }, Token));

		// Assert
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a read timeout while the session enters configuration mode, before the first line, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenEnteringConfigurationModeTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "configure");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the one-shot client reports the failure of a line as the session does.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheReplyOfALineTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "set x");
		_ = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Token));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that a read timeout of a host driver's own commit, which writes its lines without a commit plan, is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCommitWithoutAPlanTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { Commit = static (context, token) => ApplyAsync(context, token) };
		await using DeviceSession session = await OpenHostAsync(device, driver);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time in a host driver's own commit without a plan is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task CommitAsync_WhenAPatternRunsOutOfMatchTimeInAHostCommitWithoutAPlan_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new()
		{
			Commit = static async (context, token) =>
			{
				await context.WriteLineAsync("apply", token);
				DriverReadResult read = await context.ReadUntilAsync(new DriverRead { Patterns = [new ReadPattern { Pattern = "(?=a)(a+)+$", Role = ReadPatternRole.Expect }] }, token);
				return read.Text;
			},
		};
		await using DeviceSession session = await OpenHostAsync(device, driver);
		_ = device.Transport.On("apply\n", "apply\r\n" + new string('a', 40) + "!");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a read timeout of a commit that a driver builds and runs without a plan is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitWithAsync_WhenACommitWithoutAPlanTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitWithAsync(static (context, token) => ApplyAsync(context, token), comment: null, detail: null, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a host driver's commit that runs a plan and then fails while it reads is not retriable: the commit line was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCommitFailsAfterItsPlan_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { ReadsAfterPlan = true };
		await using DeviceSession session = await OpenHostAsync(device, driver);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
		Assert.NotEmpty(device.Commits);
	}

	/// <summary>
	/// Verifies that a failure before the commit line of the engine's own commit, while the configuration mode is entered, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenEnteringConfigurationModeTimesOutBeforeTheCommitLine_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "configure");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a commit check that times out stays retriable: a check applies nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenACheckTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Commit = stock.Commit with { Features = CommitFeatures.Check, CheckCommand = "commit check", CheckSuccessPatterns = ["check ok"] } });
		Silence(device, "commit check");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { Check = true }, Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a check of a host driver's own that times out stays retriable: a check applies nothing, whoever runs it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCheckWithoutAPlanTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { Commit = static (context, token) => ApplyAsync(context, token) };
		await using DeviceSession session = await OpenHostAsync(device, driver);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { Check = true }, Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that a save that times out is not retriable: the save command is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_WhenTheSaveTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "save");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a failure to enter the mode the save runs in, before the save command, stays retriable: nothing that changes the device was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_WhenEnteringConfigurationModeTimesOutBeforeTheSaveCommand_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "configure");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
		Assert.False(session.HasSentChanges);
		Assert.Empty(device.Saves);
	}

	#endregion

	#region Raw write and raw read

	/// <summary>
	/// Verifies that a raw write that fails is not retriable and counts as sent: the device may have received it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheWriteFails_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", static _ => throw new DeviceConnectionException("The connection was lost."));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.WriteAsync("reload\n", Token));

		// Assert
		AssertFinal(failure, typeof(DeviceConnectionException));
		Assert.True(session.HasSentChanges);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time in a raw read after a raw write is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task ReadAsync_WhenAPatternRunsOutOfMatchTimeAfterARawWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, SlowLineEnds());
		await session.WriteAsync("reload\n", Token);
		_ = device.Transport.Emit(_slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a channel that closes while the answer to a raw write is read is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReadAsync_WhenTheChannelClosesAfterARawWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});
		await session.WriteAsync("reload\n", Token);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a raw read that follows no raw write stays retriable, after a command of the caller too: it only reads.
	/// </summary>
	/// <param name="rawWriteBeforeTheCommand">Whether a raw write came before the command, which another operation ends.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "Slow")]
	public async Task ReadAsync_WhenAPatternRunsOutOfMatchTimeWithoutARawWrite_IsRetriable(bool rawWriteBeforeTheCommand)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, SlowLineEnds());
		if (rawWriteBeforeTheCommand)
		{
			await session.WriteAsync("\n", Token);
		}

		_ = await session.SendCommandAsync("show clock", null, Token);
		_ = device.Transport.Emit(_slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a command that the write gate refuses after configuration lines or a raw write of the same session does not report that the device is untouched, while the lines do not count as commands of the caller.
	/// </summary>
	/// <param name="raw">Whether the change is a raw write rather than a configuration send.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_RefusedAfterAChange_DoesNotReportAnUntouchedDevice(bool raw)
	{
		// Arrange
		CandidateDevice device = new(_time);
		DeviceConnectionOptions options = TestSessions.Options("candidate_test", _time, driverRegistry: DescriptorDriver.RegistryOf(CandidateDescriptors.Base()), writeGate: new DenyingGate("reload"));
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);
		if (raw)
		{
			await session.WriteAsync("\n", Token);
		}
		else
		{
			_ = await session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token);
		}

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Token));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.True(session.HasSentChanges);
		Assert.False(session.HasSentCommands);
	}

	#endregion

	private static PlatformDescriptor SlowLineEnds()
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return stock with { Terminal = stock.Terminal with { LinefeedPattern = "(?:\r\n)|(?=a)(a+)+$" } };
	}

	#region Free-form paths

	/// <summary>
	/// Verifies that a read timeout of a command of the caller is not retriable: the command can be any command, and the device may have run it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyOfACommandTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "show clock");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a channel that closes after a command of the caller was written, here before its echo, is not retriable, for a command read to the prompt and for one read by time.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command is read by time and not to the prompt.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheChannelClosesAfterACommand_IsNotRetriable(bool readUntilQuiet)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("reload", new CommandOptions { ReadUntilQuiet = readUntilQuiet, VerifyCommandEcho = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies what a command that is read by time says when the channel closes after its echo: a timed read ends when the traffic ends, so it returns what arrived and claims no match.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_TimedAndTheChannelClosesAfterTheEcho_ReturnsWhatArrived()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [new ScriptChunk("reload\r\n")];
		});

		// Act
		CommandResult result = await session.SendCommandAsync("reload", new CommandOptions { ReadUntilQuiet = true }, Token);

		// Assert
		Assert.False(result.Failed);
	}

	/// <summary>
	/// Verifies that a failure before the command is written, while the prompt is found, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenFindingThePromptFails_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Token));

		// Assert
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.True(classified.IsRetriable);
		Assert.False(session.HasSentCommands);
	}

	/// <summary>
	/// Verifies that a read timeout of a driver's own operation after a write of it is not retriable: the session cannot know which write changes the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunDriverAsync_WhenAReadTimesOutAfterAWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.RunDriverAsync(static (context, token) => ApplyAsync(context, token), Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	#endregion

	private static async ValueTask<string> ApplyAsync(DriverContext context, CancellationToken cancellationToken)
	{
		await context.WriteLineAsync("apply", cancellationToken);
		DriverReadResult read = await context.ReadUntilPromptAsync(cancellationToken);
		return read.Text;
	}

	private sealed class DenyingGate(string denied) : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Any(write => write.Text.StartsWith(denied, StringComparison.Ordinal)) ? CommandPolicyDecision.Deny("test.denied") : CommandPolicyDecision.Allow());
	}

	private sealed class HostDriver(PlatformDescriptor? descriptor = null) : DeviceDriver((descriptor ?? CandidateDescriptors.Base()) with { Name = HOST_DRIVER })
	{
		public Func<DriverContext, CancellationToken, ValueTask<string>>? Commit { get; init; }

		public Func<DriverContext, CancellationToken, ValueTask<string>>? Save { get; init; }

		public bool ReadsAfterPlan { get; init; }

		protected internal override async ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			if (Commit is { } commit)
			{
				return await commit(context, cancellationToken);
			}

			string output = await base.CommitAsync(context, request, cancellationToken);
			if (ReadsAfterPlan)
			{
				_ = await context.ReadUntilAsync(new DriverRead { Patterns = [new ReadPattern { Pattern = "never-printed", Role = ReadPatternRole.Expect }] }, cancellationToken);
			}

			return output;
		}

		protected internal override ValueTask<string> SaveAsync(DriverContext context, string? command, CancellationToken cancellationToken) =>
			Save is { } save ? save(context, cancellationToken) : base.SaveAsync(context, command, cancellationToken);
	}
}
