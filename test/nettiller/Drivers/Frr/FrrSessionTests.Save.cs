// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrSessionTests
{
	#region Save and retrieval

	/// <summary>
	/// Verifies that <c>SaveAfter</c> saves once, from exec mode after the configuration mode was left, with <c>write memory</c> and no confirmation, and that the result says so.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_SavesOnceAfterLeavingConfigMode()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.False(result.Committed);
		Assert.Equal(1, device.SaveCount);
		List<string> writes = [.. transport.Writes.Skip(writesAfterOpen)];
		Assert.True(writes.IndexOf("end\n") < writes.IndexOf("write memory\n"));
		Assert.Equal(1, writes.Count(static write => write == "write memory\n"));
		Assert.DoesNotContain(writes, static write => write.StartsWith("copy ", StringComparison.Ordinal));
		Assert.Contains("Configuration saved to /etc/frr/zebra.conf", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply of <c>write memory</c> without the line that reports a saved file fails the save with a configuration exception that names the command and keeps the device text, and that the shell state of the session stays known.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Warning: could not open /etc/frr/zebra.conf\r\n")]
	[InlineData("Building Configuration...\r\n")]
	[InlineData("CONFIGURATION SAVED TO /etc/frr/zebra.conf\r\n")]
	[InlineData("")]
	public async Task SendConfigAsync_WithSaveAfterAndAReplyWithoutTheSavedMarker_ThrowsAConfigException(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal("Saving the configuration failed; the device did not report success.", failure.Message);
		Assert.Equal("write memory", failure.Command);
		Assert.Null(failure.MatchedError);
		Assert.Contains(reply.Trim().Replace("\r\n", "\n", StringComparison.Ordinal), failure.Output, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the reply of the scripted device, which holds one saved line per daemon, is a success, and that the line of a single daemon is enough, with a capital or a small first letter.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(FrrScript.WRITE_MEMORY_OUTPUT)]
	[InlineData("Configuration saved to /etc/frr/zebra.conf\r\n")]
	[InlineData("configuration saved to /etc/frr/zebra.conf\r\n")]
	public async Task SendConfigAsync_WithSaveAfterAndTheSavedMarker_Succeeds(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Contains("saved to /etc/frr/zebra.conf", result.Output, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that FRR has no commit model.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_OnFrr_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writes = transport.Writes.Count;

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved (<c>show running-config</c>): vtysh has no startup configuration to read back, and the refusal of the startup configuration is made before anything is written.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show running-config"] = ["Building configuration...", string.Empty, "Current configuration:", "!", "hostname n1", "!", "end"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		int writes = transport.Writes.Count;
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Contains("hostname n1", running, StringComparison.Ordinal);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
		Assert.Equal(writes, transport.Writes.Count);
	}

	#endregion
}
