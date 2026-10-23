// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="ConfigSpec.ExitTimeoutDefersToModeCheck"/>: a leaving command whose reply never ends where the platform says it should is a read timeout, unless the platform leaves the verdict to
/// the check of the mode.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigExitTimeoutTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor Described(bool defers, TimeSpan? promptTotalWait = null) =>
		VyosShell.Descriptor with
		{
			Name = "exit_probe",
			Aliases = [],
			Config = VyosShell.Descriptor.Config! with { ExitTimeoutDefersToModeCheck = defers },
			Timing = VyosShell.Descriptor.Timing with { PromptTotalWait = promptTotalWait ?? VyosShell.Descriptor.Timing.PromptTotalWait },
		};

	/// <summary>Opens a session whose read timeout is a minute, far above every bound a test measures.</summary>
	private Task<DeviceSession> OpenWithLongReadTimeoutAsync(PlatformDescriptor descriptor, ScriptedDeviceTransport transport) =>
		TestSessions.OpenAsync(transport, TestSessions.Options(descriptor.Name, _time, readTimeout: TimeSpan.FromMinutes(1), driverRegistry: DescriptorDriver.RegistryOf(descriptor)));

	/// <summary>Makes the device answer <c>exit</c> with its configuration prompt again, as a device does that ignores the command.</summary>
	private static void IgnoreExit(VyosScript device, ScriptedDeviceTransport transport)
	{
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => data.TrimEnd('\r', '\n') == "exit" && device.InConfig
			? [new ScriptChunk("exit\r\n" + device.Prompt)]
			: inner?.Invoke(data);
	}

	/// <summary>
	/// Verifies that a platform that defers to the check of the mode reports a device that ignores the leaving command as a mode failure, not as a read timeout.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyNeverEndsAndTheCheckOfTheModeDecides_FailsAsAModeFailure()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Described(defers: true), transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		IgnoreExit(device, transport);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a platform that does not defer reports the same device as a read timeout: the reply never reached the prompt the platform waits for.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyNeverEnds_FailsAsAReadTimeout()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Described(defers: false), transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		IgnoreExit(device, transport);

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a platform that defers still leaves the mode when the reply is the expected one: the flag only decides what a reply that never ends is.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyEndsAtTheExpectedPrompt_LeavesTheMode()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Described(defers: true), transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);

		// Act
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a platform that defers still fails when the device says nothing at all: the check of the mode then finds no prompt.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheDeviceSaysNothingAndTheCheckOfTheModeDecides_FailsAsAPromptSearch()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(Described(defers: true), transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		bool silent = false;
		transport.Responder = data =>
		{
			silent |= data.TrimEnd('\r', '\n') == "exit";
			return silent ? [] : inner?.Invoke(data);
		};

		// Act
		_ = await Assert.ThrowsAsync<DevicePromptNotFoundException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the close of a session writes the verifying Enter and the logout after a device that ignores the leaving command: the reply that is left to the check of the mode is bounded, so the
	/// close is still within its own time.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDeviceIgnoresTheLeavingCommand_WritesTheVerifyingEnterAndTheLogout()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await DescriptorDriver.OpenAsync(Described(defers: true), transport, _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		IgnoreExit(device, transport);
		int written = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "exit\n", "\n", "exit\n"], transport.Writes.Skip(written));
	}

	/// <summary>
	/// Verifies that a leaving command whose reply is left to the check of the mode waits for the prompt wait of the platform and not for the read timeout of the session.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyNeverEndsAndTheCheckOfTheModeDecides_WaitsForThePromptWaitOnly()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenWithLongReadTimeoutAsync(Described(defers: true, promptTotalWait: TimeSpan.FromSeconds(5)), transport);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		IgnoreExit(device, transport);
		TimeSpan started = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.InRange(_time.Elapsed - started, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6));
	}

	/// <summary>
	/// Verifies that the reply to the refusal command is bounded in the same way: a device that refuses <c>exit</c> and then ignores <c>exit discard</c> does not hold the session for the read timeout.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheRefusalCommandIsIgnoredAndTheCheckOfTheModeDecides_WaitsForThePromptWaitOnly()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenWithLongReadTimeoutAsync(Described(defers: true, promptTotalWait: TimeSpan.FromSeconds(5)), transport);
		_ = await session.SendConfigAsync(["set system time-zone UTC"], new ConfigOptions { ExitConfigMode = false }, Ct);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => data.TrimEnd('\r', '\n') == "exit discard" && device.InConfig
			? [new ScriptChunk("exit discard\r\n" + device.Prompt)]
			: inner?.Invoke(data);
		TimeSpan started = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.InRange(_time.Elapsed - started, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6));
	}

	/// <summary>
	/// Verifies that a platform that does not defer keeps waiting for the read timeout of the session: the bound belongs to the deferral only.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheReplyNeverEndsWithoutDeferral_WaitsForTheReadTimeout()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenWithLongReadTimeoutAsync(Described(defers: false, promptTotalWait: TimeSpan.FromSeconds(5)), transport);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		IgnoreExit(device, transport);
		TimeSpan started = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.True(_time.Elapsed - started >= TimeSpan.FromMinutes(1));
	}
}
