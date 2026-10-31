// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the number of configuration lines a Cisco IOS session reports as written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosConfigCountTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a line counts as sent only once it was written. When the channel is gone before the second line, the count is the one line that went out and the second line is not written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheChannelIsGoneBeforeALine_CountsOnlyTheLinesThatWereWritten()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		_ = transport.OnRegex(
			"^hostname a\n$",
			_ =>
			{
				transport.Close();
				return [new ScriptChunk("hostname a\r\nrouter(config)#")];
			});

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync(["hostname a", "hostname b"], null, Ct));

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.DoesNotContain("hostname b\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a send that cannot enter the configuration mode has written no line, and the count of the earlier send does not stay behind.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheConfigurationModeIsNotEntered_CountsNoLine()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		_ = await session.SendConfigAsync(["hostname a", "hostname b"], null, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		transport.On("configure terminal\n", "configure terminal\r\n% Configuration locked by another session\r\nrouter#");

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["hostname c"], null, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("hostname c\n", transport.Writes);
	}
}
