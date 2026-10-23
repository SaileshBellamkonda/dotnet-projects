// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how the save of the <c>frr</c> driver judges the reply of <c>write memory</c>: a save counts only when the reply holds the line that <c>vtysh</c> prints for each daemon it wrote.
/// </summary>
/// <remarks>
/// The marker comes from the capture the <see cref="FrrScript"/> reply is shaped by (<c>Configuration saved to /etc/frr/zebra.conf</c>). The text of a failed save was not captured, so the failing replies here are
/// synthetic: they are any reply that lacks the marker.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrSaveMarkerTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a reply of <c>write memory</c> without the line that reports a saved file fails the save with a configuration exception that names the command and keeps the device text.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("Warning: could not open /etc/frr/zebra.conf\r\n")]
	[InlineData("Building Configuration...\r\n")]
	[InlineData("")]
	public async Task SaveConfigAsync_WithAReplyWithoutTheSavedMarker_ThrowsAConfigException(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Equal("write memory", failure.Command);
		Assert.Null(failure.MatchedError);
		Assert.Contains(reply.Trim().Replace("\r\n", "\n", StringComparison.Ordinal), failure.Output, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that the reply of the scripted device, which holds one saved line per daemon, is a success, and that the line of a single daemon is enough.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData(FrrScript.WRITE_MEMORY_OUTPUT)]
	[InlineData("Configuration saved to /etc/frr/zebra.conf\r\n")]
	public async Task SaveConfigAsync_WithTheSavedMarker_Succeeds(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("Configuration saved to /etc/frr/zebra.conf", output, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}
}
