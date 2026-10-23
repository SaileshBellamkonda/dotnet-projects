// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the <c>frr</c> driver reads as a failure: the replies to a configuration line that <c>vtysh</c> refuses without saying "unknown command", a save in which a daemon could not write its
/// file, and the prompt of a router without a host name.
/// </summary>
/// <remarks>
/// The reply texts take the shape of what FRR 10.7.1 prints; the details after the fixed words of a refusal are made up.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrRejectionTests
{
	private const string LINE = "router bgp 65000";

	private const string SAVED_ZEBRA = "Configuration saved to /etc/frr/zebra.conf\r\n";

	private const string SAVED_STATICD = "Configuration saved to /etc/frr/staticd.conf\r\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a line the router refuses fails the send, names the refusal, and that nothing is saved although the send asks for it.
	/// </summary>
	/// <param name="reply">What the router prints between the echo of the line and the prompt.</param>
	[Theory]
	[InlineData("% Configuration failed.\r\n\r\nError description: validation failed\r\n")]
	[InlineData("% Refusing to remove the last address while it is in use\r\n")]
	[InlineData("bgpd is not running\r\n")]
	[InlineData("zebra is not running\r\n")]
	[InlineData("Please specify the AS number\r\n")]
	public async Task SendConfigAsync_WhenTheRouterRefusesALine_ThrowsAndDoesNotSave(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On(LINE + "\n", LINE + "\r\n" + reply + "n1(config)# ");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal(LINE, failure.Command);
		Assert.Equal(0, device.SaveCount);
		Assert.DoesNotContain("write memory\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the note of a line that took effect is not an error.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheRouterAppliesALineWithNotes_Succeeds()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On(LINE + "\n", LINE + "\r\n" + FrrScript.APPLIED_WITH_NOTES + "n1(config-router)# ");

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.Contains("% Configuration applied with notes:", result.Output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a save in which one daemon reports a failure between the saved lines of the others is a failed save.
	/// </summary>
	/// <param name="failureLine">The line of the daemon that failed.</param>
	[Theory]
	[InlineData("Can't backup old configuration file /etc/frr/zebra.conf.")]
	[InlineData("Can't unlink backup configuration file /etc/frr/zebra.conf.sav.")]
	[InlineData("Can't open configuration file /etc/frr/zebra.conf.XXXXXX.")]
	[InlineData("Can't save configuration file /etc/frr/zebra.conf.")]
	public async Task SaveConfigAsync_WhenADaemonCannotWriteItsFile_Throws(string failureLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failureLine);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\nBuilding Configuration...\r\n" + SAVED_ZEBRA + failureLine + "\r\n" + SAVED_STATICD + "n1# ");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("write memory", failure.Command);
		Assert.StartsWith("Can't", failure.MatchedError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the complaint about the missing <c>vtysh.conf</c>, which starts with <c>%</c>, does not fail a save.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheComplaintAboutVtyshConf_Succeeds()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n" + SAVED_ZEBRA + "n1# ");

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("Configuration saved to", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the prompt of a router without a host name, <c>(null)# </c>, is not read as configuration mode although it holds a parenthesis, and that its configuration prompts still are.
	/// </summary>
	/// <param name="prompt">The prompt.</param>
	/// <param name="expected">Whether it is configuration mode.</param>
	[Theory]
	[InlineData("(null)# ", false)]
	[InlineData("(null)(config)# ", true)]
	[InlineData("(null)(config-if)# ", true)]
	public async Task IsInConfigModeAsync_OnARouterWithoutAHostName_ReadsTheMode(string prompt, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(prompt);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("\n", "\r\n" + prompt);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Equal(expected, inConfig);
	}

	/// <summary>
	/// Verifies that a send that removes the host name leaves configuration mode and succeeds.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_ThatRemovesTheHostName_LeavesConfigurationMode()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		bool removed = false;
		bool ended = false;
		transport.OnRegex("^no hostname\n$", _ =>
		{
			removed = true;
			return [new ScriptChunk("no hostname\r\n(null)(config)# ")];
		});
		transport.OnRegex("^end\n$", _ =>
		{
			ended = true;
			return [new ScriptChunk("end\r\n(null)# ")];
		});
		transport.OnRegex("^\n$", _ => [new ScriptChunk("\r\n" + (!removed ? device.Prompt : ended ? "(null)# " : "(null)(config)# "))]);

		// Act
		_ = await session.SendConfigAsync(["no hostname"], null, Ct);

		// Assert
		Assert.Contains("end\n", transport.Writes);
	}
}
