// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

public sealed partial class DescriptorFlowTests
{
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
}
