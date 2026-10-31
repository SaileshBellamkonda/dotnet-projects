// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of how the reply of IOS XR to the commit line is judged: which shapes of the line with the time are a success, which other text is a failure, and which failures name a marker.
/// </summary>
/// <remarks>The device is the IOS XR script; the reply to the commit line is set by each test.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitReplyTests
{
	private const string PROMPT = "RP/0/RP0/CPU0:router";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a reply that is empty, or holds only blank lines, is the reply of a commit that worked.
	/// </summary>
	/// <param name="reply">The text the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("")]
	[InlineData("\r\n")]
	[InlineData("\r\n\r\n")]
	[InlineData("  \r\n")]
	public async Task CommitAsync_WithAnEmptyOrBlankReply_Succeeds(string reply)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + reply + PROMPT + "(config)#");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the shapes of the line with the time that are a success on their own: a fraction is optional, the day has one or two digits, the zone is any word without a space, and neither the month nor a number
	/// is checked against its range. Surrounding white space is allowed.
	/// </summary>
	/// <param name="timeLine">The line the device prints before its output.</param>
	[Theory]
	[InlineData("Mon Jan  1 00:00:00.000 UTC")]
	[InlineData("Mon Jan  1 00:00:00 UTC")]
	[InlineData("Sun Dec 31 23:59:59.999999 UTC")]
	[InlineData("Tue Feb 12 09:05:01.5 CEST")]
	[InlineData("Wed Mar  3 03:03:03 UTC+1")]
	[InlineData("Thu Apr 14 14:14:14 GMT+01:00")]
	[InlineData("Fri May 15 15:15:15 +0100")]
	[InlineData("Sat Jun 16 16:16:16 +05:30")]
	[InlineData("Mon Jan  1 00:00:00 utc")]
	[InlineData("Mon Jan  1 00:00:00 UTC!")]
	[InlineData("Mon Foo  1 00:00:00 UTC")]
	[InlineData("Mon Dec 32 25:61:61 UTC")]
	[InlineData("  Mon Jan  1 00:00:00.000 UTC  ")]
	public async Task CommitAsync_WithTimeLineShapes_Succeeds(string timeLine)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + timeLine + "\r\n" + PROMPT + "(config)#");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that is not exactly one line with the time is a rejected commit: a different case or length of a word, a number of the wrong width, a missing zone, a year or a second date, the parts
	/// in another order, a comma for the fraction, two lines with the time, a line with the time beside another line, and a log-style line.
	/// </summary>
	/// <param name="reply">The text the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("mon Jan  1 00:00:00 UTC\r\n")]
	[InlineData("Monday Jan  1 00:00:00 UTC\r\n")]
	[InlineData("Mon Jan 100 00:00:00 UTC\r\n")]
	[InlineData("Mon Jan  1 0:00:00 UTC\r\n")]
	[InlineData("Mon Jan  1 00:00:00\r\n")]
	[InlineData("Mon Jan  1 2030 00:00:00 UTC\r\n")]
	[InlineData("00:00:00 Mon Jan  1 UTC\r\n")]
	[InlineData("Mon Jan  1 00:00:00,000 UTC\r\n")]
	[InlineData("Mon Jan  1 00:00:00 UTC\r\nMon Jan  1 00:00:01 UTC\r\n")]
	[InlineData("Mon Jan  1 00:00:00 UTC\r\nsomething else\r\n")]
	[InlineData("something else\r\nMon Jan  1 00:00:00 UTC\r\n")]
	[InlineData("%MGBL-LIBTARCFG-6-COMMIT : Configuration committed by user 'backupsvc'.\r\n")]
	public async Task CommitAsync_WithTextThatIsNotOneTimeLine_IsRejected(string reply)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + reply + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", failure.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.False(string.IsNullOrWhiteSpace(failure.Output));
	}

	/// <summary>
	/// Verifies that a reply which is a failure but starts with none of the three recognised markers is still a rejected commit, and that it names no marker: the words differ in case or spelling, or the error word
	/// stands in the middle of a line.
	/// </summary>
	/// <param name="reply">The text the device prints between the echo and the prompt.</param>
	[Theory]
	[InlineData("% Invalid command\r\n")]
	[InlineData("% Incomplete command.\r\n")]
	[InlineData("% Ambiguous command\r\n")]
	[InlineData("error: could not be processed\r\n")]
	[InlineData("Error: mixed case\r\n")]
	[InlineData("%Error opening the file\r\n")]
	[InlineData("The commit failed to apply\r\n")]
	[InlineData("Failed\r\n")]
	[InlineData("WARNING: check the configuration\r\n")]
	[InlineData("% Authorization failed\r\n")]
	[InlineData("this line holds an ERROR in the middle\r\n")]
	public async Task CommitAsync_WithAnUnrecognisedFailureText_IsRejectedWithoutAMarker(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + reply + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Null(failure.MatchedError);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.DoesNotContain(reply.Trim(), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the exception of a rejected commit carries the device text in its output and none of it in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithARejectedReply_CarriesTheDeviceTextInTheOutputOnly()
	{
		// Arrange
		const string REPLY = "ERROR: the commit could not be processed";
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + REPLY + "\r\n" + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Contains(REPLY, failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(REPLY, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(PROMPT, failure.Message, StringComparison.Ordinal);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		return (session, transport);
	}
}
