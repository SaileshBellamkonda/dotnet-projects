// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the flows a descriptor describes (prepare, enable, configuration mode, clean-up) run by a session over a scripted device with modes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DescriptorFlowTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a session writes Enter, finds the base prompt with a second Enter, and then runs the setup steps of the descriptor in order.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WritesEnterThenTheSetupStepsInOrder()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Assert
		Assert.Equal(["\n", "\n", "terminal width 511\n", "terminal length 0\n"], device.Transport.Writes);
		Assert.True(session.IsShellStateKnown);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a platform whose setup changes the prompt finds the base prompt after the setup steps: the session writes Enter, runs the steps, and writes one Enter after the last.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheBasePromptAfterTheSetup_WritesTheStepsThenTheEnterThatFindsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		descriptor = descriptor with { Prompt = descriptor.Prompt with { BasePromptAfterSetup = true } };

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, time);

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], device.Transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a platform that finds its base prompt after the setup and has no setup step writes the second Enter right after the first one, and still finds the base prompt.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheBasePromptAfterTheSetupAndNoSteps_FindsTheBasePromptWithTheSecondEnter()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = ios with { Setup = [], Prompt = ios.Prompt with { BasePromptAfterSetup = true } };

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, time);

		// Assert
		Assert.Equal(["\n", "\n"], device.Transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the base prompt is shortened to the length the descriptor asks for.
	/// </summary>
	[Fact]
	public async Task OpenAsync_ShortensTheBasePromptAsTheDescriptorAsks()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, host: "a-very-long-device-name");

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Assert
		Assert.Equal("a-very-long-devi", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the enable flow types the secret once, never logs it, and ends privileged.
	/// </summary>
	[Fact]
	public async Task EnableAsync_TypesTheSecretOnce_AndNeverLogsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		CapturingLogger logger = new();
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time, logger);
		int before = device.Transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Token);

		// Assert
		Assert.Equal(PlatformMode.Enable, device.Mode);
		Assert.Equal(1, device.SecretsTyped);
		Assert.Contains(TestSessions.SECRET + "\n", device.Transport.Writes.Skip(before));
		Assert.DoesNotContain(TestSessions.SECRET, logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.SECRET, output, StringComparison.Ordinal);
		Assert.True(await session.IsEnabledAsync(Token));
	}

	/// <summary>
	/// Verifies that a session that is already privileged only checks the prompt and writes no enable command.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAlreadyPrivileged_WritesOnlyTheProbe()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Token);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], device.Transport.Writes.Skip(before));
		Assert.Equal(0, device.SecretsTyped);
	}

	/// <summary>
	/// Verifies that a wrong secret is typed once only: the device asks again, the flow stops, and the failure names no secret and leaves the shell state known.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithAWrongSecret_StopsAfterOneAttempt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time, secret: "wrong-secret");

		// Act
		DeviceModeException error = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Token));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, error.Kind);
		Assert.Equal(1, device.SecretsTyped);
		Assert.DoesNotContain("wrong-secret", error.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Password", error.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that when the device asks for a secret that the session does not have, nothing is typed, because an empty answer can lock an account, and the shell state stays known.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceAsksForASecretTheSessionLacks_TypesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time, secret: null);

		// Act
		DeviceAuthenticationException error = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => session.EnableAsync(Token));

		// Assert
		Assert.Equal(0, device.SecretsTyped);
		Assert.Contains("enable secret", error.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a device that needs no secret is entered without one.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceAsksForNoSecret_TypesNone()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time) { RequiresSecret = false };
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time, secret: null);

		// Act
		_ = await session.EnableAsync(Token);

		// Assert
		Assert.Equal(PlatformMode.Enable, device.Mode);
		Assert.Equal(0, device.SecretsTyped);
	}

	/// <summary>
	/// Verifies that leaving the enable mode writes the exit command of the descriptor and ends unprivileged.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_WritesTheExitCommand()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.ExitEnableModeAsync(Token);

		// Assert
		Assert.Contains("disable\n", device.Transport.Writes.Skip(before));
		Assert.Equal(PlatformMode.User, device.Mode);
		Assert.False(await session.IsEnabledAsync(Token));
	}

	/// <summary>
	/// Verifies that entering and leaving the configuration mode follow the commands of the descriptor.
	/// </summary>
	[Fact]
	public async Task ConfigMode_EnterAndExit_FollowTheDescriptor()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(cancellationToken: Token);
		bool inConfig = await session.IsInConfigModeAsync(Token);
		_ = await session.ExitConfigModeAsync(Token);

		// Assert
		Assert.True(inConfig);
		Assert.Equal(PlatformMode.Enable, device.Mode);
		Assert.Contains("configure terminal\n", device.Transport.Writes.Skip(before));
		Assert.Contains("end\n", device.Transport.Writes.Skip(before));
	}

	/// <summary>
	/// Verifies that a device which refuses to enter the configuration mode raises a mode failure that carries no device text and does not poison the session.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheDeviceRefuses_ThrowsAModeFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		DeviceModeException error = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(cancellationToken: Token));

		// Assert
		Assert.Equal(DeviceModeKind.Config, error.Kind);
		Assert.DoesNotContain("Invalid", error.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a configuration set enters the mode, writes one line per transport write, and leaves the mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WritesOneLinePerWrite_BetweenEnterAndExit()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname lab", "interface lo0"], cancellationToken: Token);

		// Assert
		string[] written = [.. device.Transport.Writes.Skip(before).Where(static write => write != "\n")];
		Assert.Equal(["configure terminal\n", "hostname lab\n", "interface lo0\n", "end\n"], written);
		Assert.Equal(2, session.ConfigLinesSent);
		Assert.False(result.Saved);
		Assert.Equal(PlatformMode.Enable, device.Mode);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send, leaves the configuration mode, and reports the line without the device text in the message.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_StopsAndLeavesTheMode()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		DeviceConfigException error = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["hostname lab", "bad line", "never sent"], cancellationToken: Token));

		// Assert
		Assert.Equal(1, error.LineIndex);
		Assert.Equal(1, error.RetainedLineCount);
		Assert.Equal(2, session.ConfigLinesSent);
		Assert.DoesNotContain("never sent\n", device.Transport.Writes);
		Assert.Equal(PlatformMode.Enable, device.Mode);
		Assert.True(session.IsShellStateKnown);
		Assert.DoesNotContain("Invalid", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line with a line break is refused before anything is written, and that the refusal leaves the shell state known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithALineBreak_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["hostname lab", "line one\nline two"], cancellationToken: Token));

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a command sent without looking for the prompt first ends at the prompt line, which holds more than the base prompt, and writes only the command.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutRefreshPrompt_EndsAtThePromptLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		_ = device.Show("show clock", "12:00:00 UTC");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { RefreshPrompt = false }, Token);

		// Assert
		Assert.Equal(["show clock\n"], device.Transport.Writes.Skip(before));
		Assert.Equal("12:00:00 UTC", result.Output);
	}

	/// <summary>
	/// Verifies that a command looks for the prompt first by default, so a prompt that changed since the last command is the one the read ends at.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ByDefault_WritesEnterThenTheCommand()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		_ = device.Show("show clock", "12:00:00 UTC");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", cancellationToken: Token);

		// Assert
		Assert.Equal(["\n", "show clock\n"], device.Transport.Writes.Skip(before));
		Assert.Equal("12:00:00 UTC", result.Output);
		Assert.Equal("router#", result.Prompt);
	}

	/// <summary>
	/// Verifies that closing a session right after the open, at the user prompt, writes the logout command at once: the prompt the open ended at shows the mode.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AtTheUserPrompt_LogsOutAtOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], device.Transport.Writes.Skip(before));
		Assert.True(device.Transport.Disposed);
	}

	/// <summary>
	/// Verifies that closing a session that is left in the configuration mode leaves the mode before it logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InTheConfigurationMode_LeavesTheModeFirst()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Token);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		string[] written = [.. device.Transport.Writes.Skip(before).Where(static write => write != "\n")];
		Assert.Equal(["end\n", "exit\n"], written);
		Assert.Equal(PlatformMode.Enable, device.Mode);
	}

	/// <summary>
	/// Verifies that closing a poisoned session writes nothing to the device and still closes the transport.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAnOperationFailed_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		session.NoteOperationFailure(new IOException("channel failed"));
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.True(device.Transport.Disposed);
	}

	/// <summary>
	/// Verifies that closing a session twice is harmless and writes the logout once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_Twice_LogsOutOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		await session.DisposeAsync();
		await session.DisposeAsync();

		// Assert
		Assert.Single(device.Transport.Writes, static write => write == "exit\n");
	}

	/// <summary>
	/// Verifies that a descriptor whose logout command is empty writes no logout at all.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAnEmptyLogoutCommand_WritesNoLogout()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos() with { Terminal = new TerminalSpec { LogoutCommand = string.Empty } };
		DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, time);
		int before = device.Transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.DoesNotContain("exit\n", device.Transport.Writes.Skip(before));
	}

	/// <summary>
	/// Verifies that an optional setup step that the device never answers is skipped and the session still opens.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAnOptionalStepThatTimesOut_StillOpens()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		device.Transport.On("quiet step\n", string.Empty);
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos() with
		{
			Setup = [new SetupStep { Command = "quiet step", Expect = "never-printed", Optional = true, VerifyEcho = false, Timeout = TimeSpan.FromSeconds(2) }],
		};

		// Act
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, device.Transport, time);

		// Assert
		Assert.Contains("quiet step\n", device.Transport.Writes);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a required setup step that is never answered fails the open, and that the transport is closed without a logout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithARequiredStepThatTimesOut_FailsAndClosesWithoutALogout()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		device.Transport.On("quiet step\n", string.Empty);
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos() with
		{
			Setup = [new SetupStep { Command = "quiet step", Expect = "never-printed", VerifyEcho = false, Timeout = TimeSpan.FromSeconds(2) }],
		};

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => DescriptorDriver.OpenAsync(descriptor, device.Transport, time));

		// Assert
		Assert.True(device.Transport.Disposed);
		Assert.DoesNotContain("exit\n", device.Transport.Writes);
	}
}
