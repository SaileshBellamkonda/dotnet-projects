// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of the key the driver sends to end a line: a carriage return, which every RouterOS terminal takes for Enter. A line feed is not enough everywhere: RouterOS 7.17 drew no new prompt after one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class MikroTikEnterTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string IDENTITY_PRINT = "/system identity print";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a session opens and runs a command on a router that takes a carriage return for Enter and ignores a line feed.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnARouterThatIgnoresALineFeed_ReturnsTheReply()
	{
		// Arrange
		MikroTikScript device = new() { IgnoresLineFeed = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync(IDENTITY_PRINT, null, Ct);

		// Assert
		Assert.Equal("name: CHR", result.Output.Trim('\r', '\n').Trim());
		Assert.Contains(IDENTITY_PRINT + "\r", transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains('\n', StringComparison.Ordinal));
	}
}
