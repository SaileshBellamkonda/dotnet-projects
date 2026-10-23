// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the Enter that the close writes to ask for the mode before the logout: it is skipped when the base mode is known, and kept whenever the last prompt may no longer show where the
/// session is.
/// </summary>
/// <remarks>
/// <para>
/// The base mode is known when the last read of the session ended at the whole prompt of the platform, nothing was written, read or received after it, no read of the session failed or ran out of time,
/// the last operation did not fail, the session did not sit idle for a quiet window, and the prompt shows the user or the privileged mode. The fake clock makes the cost of the probe exact: one quiet
/// window of the mode checks (200 ms).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CloseProbeTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(200);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the device types of the catalogue whose platform has a mode the close may have to leave, which is what the probe asks about.</summary>
	public static TheoryData<string> ModedPlatforms => [.. SetupLatencyDevices.All.Where(static device => AllDrivers.Registry.Resolve(device.DeviceType).SupportsConfigMode).Select(static device => device.Id)];

	/// <summary>Gets the moded device types of the catalogue whose open ends at a prompt (the last setup step of VyOS ends at an expected text).</summary>
	public static TheoryData<string> OpenEndsAtAPromptPlatforms => [.. ModedPlatforms.Select(static row => row.Data).Where(static deviceType => deviceType != "vyos")];

	/// <summary>Gets the moded device types of the catalogue whose prompt is one line, so the reply of a command ends at the whole prompt.</summary>
	public static TheoryData<string> OneLinePromptPlatforms => [.. ModedPlatforms.Select(static row => row.Data).Where(static deviceType => deviceType != "nokia_srl")];

	private static string[] Writes(ScriptedDeviceTransport transport, int from) => [.. transport.Writes.Skip(from)];

	private Task<DeviceSession> OpenIosAsync(ModalDevice device) => DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);

	/// <summary>
	/// Verifies, for every platform with a mode to leave whose open ends at a prompt, that a close right after the open writes no Enter before the logout and waits for no quiet window: the prompt the open
	/// ended at shows the base mode.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(OpenEndsAtAPromptPlatforms))]
	public async Task DisposeAsync_RightAfterTheOpen_PaysNoQuietWindow(string deviceType)
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(candidate => candidate.Id == deviceType);
		WallClockTransport transport = device.Play(_time, sleep: false);
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(deviceType, _time), Ct);
		TimeSpan opened = _time.Elapsed;
		int events = transport.Events.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - opened);
		Assert.DoesNotContain(transport.Events.Skip(events), static line => line.EndsWith(" write  \\n", StringComparison.Ordinal) || line.EndsWith(" write  \\r\\n", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an open whose last setup step ends at an expected text, not at a prompt, keeps the probe of a close right after it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RightAfterAnOpenThatEndedAtAnExpectedText_ProbesFirst()
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(static candidate => candidate.DeviceType == "vyos");
		WallClockTransport transport = device.Play(_time, sleep: false);
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(device.Id, _time), Ct);
		TimeSpan opened = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(_window, _time.Elapsed - opened);
	}

	/// <summary>
	/// Verifies, for every platform with a mode to leave and a prompt of one line, that a close right after a command pays no quiet window: the reply of the command ended at the whole prompt.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	[Theory]
	[MemberData(nameof(OneLinePromptPlatforms))]
	public async Task DisposeAsync_RightAfterACommand_PaysNoQuietWindow(string deviceType)
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(candidate => candidate.Id == deviceType);
		WallClockTransport transport = device.Play(_time, sleep: false);
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(deviceType, _time), Ct);
		_ = await session.SendCommandAsync(device.Command, null, Ct);
		TimeSpan commanded = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - commanded);
	}

	/// <summary>
	/// Verifies that a platform that shows the mode in a line above the prompt line keeps the probe after a command: the reply ended at the prompt line alone, which cannot tell a candidate from the running mode.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterACommandOnAPlatformWithAContextLine_ProbesFirst()
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All.Single(static candidate => candidate.DeviceType == "nokia_srl");
		WallClockTransport transport = device.Play(_time, sleep: false);
		DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(device.Id, _time), Ct);
		_ = await session.SendCommandAsync(device.Command, null, Ct);
		TimeSpan commanded = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(_window, _time.Elapsed - commanded);
	}

	/// <summary>
	/// Verifies that a close just inside the quiet window after the last prompt still trusts it: the logout is written at once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_JustBeforeTheSessionCountsAsIdle_WritesOnlyTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		int before = device.Transport.Writes.Count;
		_time.Advance(_window - TimeSpan.FromTicks(1));

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a session that sat idle for a quiet window asks for the prompt before the logout: the device may have timed out its shell or printed a notice in the meantime.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterTheSessionSatIdle_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		int before = device.Transport.Writes.Count;
		_time.Advance(_window);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a session whose last operation was cancelled asks for the prompt before the logout when its driver still cleans up (a driver that restores a setting of the device).
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterACancelledCommand_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		RestoringDriver driver = new();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add(driver.Name, () => driver).Build();
		DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(driver.Name, _time, driverRegistry: registry));
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		_ = device.Transport.OnRegex("^slow\n$", _ =>
		{
			cancellation.Cancel();
			return [];
		});
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("slow", cancellationToken: cancellation.Token));
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a session a caller marked as failed asks for the prompt before the logout when its driver still cleans up: the engine no longer vouches for the shell.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterTheCallerReportedAFailure_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		RestoringDriver driver = new();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add(driver.Name, () => driver).Build();
		DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(driver.Name, _time, driverRegistry: registry));
		session.NoteOperationFailure(new IOException("the caller lost track of the shell"));
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a read that ran out of time without ending the session (a setup step some devices never answer) makes the close ask for the prompt, even when later steps ended at the prompt: the
	/// engine saw the device fall silent once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAReadTimedOutInTheSession_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		_ = device.Transport.On("quiet step\n", string.Empty);
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = ios with
		{
			Setup = [new SetupStep { Command = "quiet step", Expect = "never-printed", Optional = true, VerifyEcho = false, Timeout = TimeSpan.FromSeconds(2) }, .. ios.Setup],
		};
		DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, _time);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a session the caller left in the configuration mode asks for the prompt and leaves the mode before the logout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InTheConfigurationMode_ProbesAndLeavesTheModeFirst()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		DeviceSession session = await OpenIosAsync(device);
		_ = await session.EnterConfigModeAsync(null, Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "end\n", "\n", "exit\n"], Writes(device.Transport, before));
		Assert.Equal(PlatformMode.Enable, device.Mode);
	}

	/// <summary>
	/// Verifies that an operation that failed makes the close ask for the prompt, even when its failure left the shell at a known prompt: a refused mode change does not end where it meant to.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterARefusedModeChange_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a raw read of the channel makes the close ask for the prompt: the session did not see what the read took.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterARawRead_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		_ = await session.ReadAsync(Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that discarding what the device sent (the buffer clear of the kept tests) makes the close ask for the prompt: the session did not see what was discarded.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterTheBufferWasCleared_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		_ = await session.ClearBufferAsync(backoff: false, cancellationToken: Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a raw write makes the close ask for the prompt: the last prompt the session read came before it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterARawWrite_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		await session.WriteAsync("show clock\n", Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that text the device printed behind the last prompt, within its quiet window, makes the close ask for the prompt: the device said something after the prompt the session read.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDevicePrintedANoticeBehindTheLastPrompt_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = device.Transport.Responder;
		device.Transport.Responder = write => write == "terminal length 0\n"
			? [.. inner?.Invoke(write) ?? [], new ScriptChunk("\r\n%LINK-3-UPDOWN: Interface Gi0/1, changed state to up", TimeSpan.FromMilliseconds(100))]
			: inner?.Invoke(write);
		DeviceSession session = await OpenIosAsync(device);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a command whose reply ended at an expected text, not at a prompt, makes the close ask for the prompt.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterACommandThatEndedAtAnExpectedText_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		_ = device.Show("show clock", "12:00:00 UTC");
		DeviceSession session = await OpenIosAsync(device);
		_ = await session.SendCommandAsync("show clock", new CommandOptions { ReplyEndPattern = "UTC" }, Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a read that ended at an expected text, with nothing written since the prompt before it, makes the close ask for the prompt: the last read did not end at a prompt.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAReadThatEndedAtAnExpectedTextWithoutAWrite_ProbesBeforeTheLogout()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await OpenIosAsync(device);
		_ = device.Transport.Emit("\r\n%SYS-5-RESTART: System restarted");
		DriverRead notice = new() { Patterns = [new ReadPattern { Pattern = "restarted", Role = ReadPatternRole.Expect }], Settle = TimeSpan.Zero };
		_ = await session.RunDriverAsync((context, token) => context.ReadUntilAsync(notice, token), Ct);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], Writes(device.Transport, before));
	}

	/// <summary>
	/// Verifies that a context without a session around it never vouches for its last prompt, so a flow run over it always asks.
	/// </summary>
	[Fact]
	public void PromptIsCurrent_OnAContextWithoutASession_IsFalse()
	{
		// Arrange
		FakeDriverContext context = new(VendorDescriptors.CiscoIos());

		// Act
		bool current = context.PromptIsCurrent;

		// Assert
		Assert.False(current);
	}

	/// <summary>A driver on the IOS-shaped test descriptor that says its cleanup restores a setting of the device, so the close cleans up even when the state of the shell is not known.</summary>
	private sealed class RestoringDriver() : DeviceDriver(VendorDescriptors.CiscoIos())
	{
		public string Name => Platform.Name;

		public override bool CleanupRestoresDeviceSettings => true;
	}
}
