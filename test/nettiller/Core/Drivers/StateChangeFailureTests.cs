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
public sealed partial class StateChangeFailureTests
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
