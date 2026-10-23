// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of prompt detection and of the sanitize helpers that depend on the base prompt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionPromptTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Sanitize helpers

	/// <summary>
	/// Verifies command normalization: trailing whitespace is replaced by exactly one Enter key.
	/// </summary>
	[Theory]
	[InlineData("show version", "show version\n")]
	[InlineData("show version\r\n\r\n", "show version\n")]
	[InlineData("show version   ", "show version\n")]
	[InlineData("", "\n")]
	public async Task AsTypedLine_EndsWithSingleReturn(string command, string expected)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		string result = session.AsTypedLine(command);

		// Assert
		Assert.Equal(expected, result);
	}

	#endregion

	/// <summary>
	/// Verifies that the prompt is the last line with its terminator.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_OnIos_ReturnsTheLastLineIncludingTheTerminator()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		string prompt = await session.FindPromptAsync(Ct);

		// Assert
		Assert.Equal("router#", prompt);
	}

	/// <summary>
	/// Verifies that the last of several lines is the prompt.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WithBannerLinesBeforeThePrompt_ReturnsOnlyTheLastLine()
	{
		// Arrange
		CiscoIosScript device = new("edge01", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.On("\n", "\r\nWarning: unauthorized access prohibited\r\n\r\nedge01#");

		// Act
		string prompt = await session.FindPromptAsync(Ct);

		// Assert
		Assert.Equal("edge01#", prompt);
	}

	/// <summary>
	/// Verifies that the base prompt drops the terminator.
	/// </summary>
	[Fact]
	public async Task SetBasePromptAsync_StripsTheTrailingTerminator()
	{
		// Arrange
		CiscoIosScript device = new("lab-sw", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		await session.ExitEnableModeAsync(Ct);

		// Act
		PlatformMode mode = await session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);

		// Assert
		Assert.Equal(PlatformMode.User, mode);
		Assert.Equal("lab-sw", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a prompt which the device shows without a terminator is refused and that the base prompt stays as it was.
	/// </summary>
	[Fact]
	public async Task SetBasePromptAsync_WhenPatternEndsOutsideATerminator_ThrowsDevicePromptNotFoundException()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.On("\n", "\r\nrout");

		// Act
		Task<PlatformMode> rebase = session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);

		// Assert
		await Assert.ThrowsAsync<DevicePromptNotFoundException>(() => rebase);
		Assert.Equal("router", session.BasePrompt);
	}
}
