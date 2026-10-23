// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the mode flows write, and of the verdict on the privileged mode, in the cases the platform description decides.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ModeWriteTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a privileged prompt after the secret does not decide when the prompt the device shows afterwards is the user prompt.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceShowsTheUserPromptAfterwards_Fails()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device("router>");
		_ = transport.On("enable\n", "enable\r\nrouter#");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), transport, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
	}

	/// <summary>
	/// Verifies that leaving the configuration mode writes nothing on a session that logged in to the privileged shell, which is that mode.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_OnAPrivilegedLogin_WritesNothing()
	{
		// Arrange
		LinuxShellScript shell = new(userName: "root");
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int before = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Empty(output);
		Assert.Equal(before, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a platform without a logout command writes nothing when the session closes in a base mode.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAnEmptyLogoutCommand_WritesNothing()
	{
		// Arrange
		PlatformDescriptor cisco = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = cisco with { Terminal = cisco.Terminal with { LogoutCommand = string.Empty } };
		ScriptedDeviceTransport transport = Device("router#");
		DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);
		int before = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(before, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that an expected reply that is the prompt pattern of the platform is taken as the prompt, so a platform that trusts it is not asked for the mode again.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheExpectedReplyIsThePromptPattern_TakesTheModeFromIt()
	{
		// Arrange
		PlatformDescriptor srl = VendorDescriptors.NokiaSrl();
		PlatformDescriptor descriptor = srl with { Prompt = srl.Prompt with { TrustsReplyPrompt = true } };
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);
		int before = transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n"], transport.Writes.Skip(before));
	}

	/// <summary>
	/// Verifies that a platform whose prompt changes with the mode has its base prompt learned again after the command that enters configuration mode.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenThePlatformRebasesOnAModeChange_LearnsThePromptAgain()
	{
		// Arrange
		PlatformDescriptor cisco = VendorDescriptors.CiscoIos();
		PlatformDescriptor descriptor = cisco with { Prompt = cisco.Prompt with { RebaseOnModeChange = true } };
		ScriptedDeviceTransport transport = Device("router#");
		transport.Responder = write =>
		{
			if (write != "configure terminal\n")
			{
				return null;
			}

			transport.Prompt = "cfg1(config)#";
			return [new ScriptChunk("configure terminal\r\n" + transport.Prompt)];
		};
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, _time);
		int before = transport.Writes.Count;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		string learned = await session.FindPromptAsync(Ct);

		// Assert
		Assert.Equal(["\n", "configure terminal\n", "\n", "\n"], transport.Writes.Skip(before));
		Assert.Equal("cfg1(config)#", learned);
		Assert.Equal("cfg1(config)", session.BasePrompt);
	}

	private ScriptedDeviceTransport Device(string prompt)
	{
		ScriptedDeviceTransport transport = new(_time, prompt);
		_ = transport.Emit(prompt);
		return transport;
	}
}
