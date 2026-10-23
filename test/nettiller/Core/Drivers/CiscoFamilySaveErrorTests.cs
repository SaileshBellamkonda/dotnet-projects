// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that a save on a platform of the Cisco family (IOS, NX-OS and EOS) fails when the reply holds a line that starts with the percent-sign error word, which is what a router prints when it cannot open or write
/// the startup configuration.
/// </summary>
/// <remarks>
/// The other percent-sign texts (<c>% Unknown command</c>, <c>% Authorization failed</c>) are deliberately not judged: <see cref="CiscoIosSaveBehaviourTests"/> pins them as not a failure.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoFamilySaveErrorTests
{
	private const string COPY_COMMAND = "copy running-config startup-config";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a reply with an error line after the echo fails the save with a configuration rejection that names the save command and the matched line, is not retriable, and holds no device text in its message.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	/// <param name="command">The save command the platform sends.</param>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("cisco_nxos", COPY_COMMAND, "%Error opening bootflash:/startup-config (Permission denied)\r\n")]
	[InlineData("arista_eos", COPY_COMMAND, "%Error opening flash:/startup-config (Permission denied)\r\n")]
	public async Task SaveConfigAsync_WithAnErrorLine_ThrowsAConfigRejection(string deviceType, string command, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(reply);
		(DeviceSession session, ScriptedDeviceTransport transport, string prompt) = await OpenAsync(deviceType);
		await using DeviceSession scope = session;
		transport.On(command + "\n", command + "\r\n" + reply + prompt);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(command, failure.Command);
		Assert.NotNull(failure.MatchedError);
		Assert.StartsWith("%Error", failure.MatchedError, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.DoesNotContain(reply.Trim(), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply whose only mention of the error word is in the middle of a line, or in a longer word, is not taken for a failed save.
	/// </summary>
	/// <param name="deviceType">The device type of the platform.</param>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("cisco_nxos", "Copy complete.\r\n")]
	[InlineData("arista_eos", "Copy completed successfully.\r\n")]
	public async Task SaveConfigAsync_WithoutAnErrorLine_Succeeds(string deviceType, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(reply);
		(DeviceSession session, ScriptedDeviceTransport transport, string prompt) = await OpenAsync(deviceType);
		await using DeviceSession scope = session;
		string command = deviceType == "cisco_ios" ? "write memory" : COPY_COMMAND;
		transport.On(command + "\n", command + "\r\n" + reply + prompt);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Null(failure);
		Assert.True(session.IsShellStateKnown);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, string Prompt)> OpenAsync(string deviceType)
	{
		switch (deviceType)
		{
			case "cisco_ios":
				CiscoIosScript ios = new("router", startPrivileged: true);
				ScriptedDeviceTransport iosTransport = ios.Attach(_time);
				return (await TestSessions.OpenAsync(deviceType, iosTransport, _time), iosTransport, ios.Prompt);
			case "cisco_nxos":
				NxosScript nxos = new("switch", startPrivileged: true);
				ScriptedDeviceTransport nxosTransport = nxos.Attach(_time);
				return (await TestSessions.OpenAsync(deviceType, nxosTransport, _time), nxosTransport, nxos.Prompt);
			case "arista_eos":
				EosScript eos = new("arista1", startPrivileged: true);
				ScriptedDeviceTransport eosTransport = eos.Attach(_time);
				return (await TestSessions.OpenAsync(deviceType, eosTransport, _time), eosTransport, eos.Prompt);
			default:
				throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Unknown device type.");
		}
	}
}
