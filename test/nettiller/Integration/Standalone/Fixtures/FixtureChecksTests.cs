// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The checks that the recorder and the scan of the committed fixtures share, against fixed texts: a clean fixture has no problem, and each kind of leftover is reported by name, in the part of the fixture where it was.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureChecksTests
{
	private const string LINUX_ID = "67dc3daf62e91745d4ba6d97522ac8f4";

	/// <summary>Verifies that a transcript and results with nothing left for the rules and the masker to change have no problem.</summary>
	[Fact]
	public void Problems_ACleanFixture_ReportsNothing()
	{
		// Arrange
		SessionRecording recording = Recording(new Guid(LINUX_ID), "user@lab-host:~$ uname\r\nLinux\r\nuser@lab-host:~$ ", "uname\r");

		// Act
		IReadOnlyList<string> problems = FixtureChecks.Problems(RecordedPlatforms.Linux, recording, [Result("Linux")]);

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>Verifies that a header without the fixed session id of the platform is reported.</summary>
	[Fact]
	public void Problems_ARandomSessionId_IsReported()
	{
		// Arrange
		SessionRecording recording = Recording(Guid.NewGuid(), "$ ", "uname\r");

		// Act
		IReadOnlyList<string> problems = FixtureChecks.Problems(RecordedPlatforms.Linux, recording, [Result("Linux")]);

		// Assert
		Assert.Equal(["The header does not carry the fixed session id of the platform."], problems);
	}

	/// <summary>Verifies that a leftover is reported in the part of the fixture where it stands: what the device sent, what the session wrote, or the results of the live run, and that a secret literal of the lab login is reported too.</summary>
	/// <param name="read">The text the device sent.</param>
	/// <param name="written">The text the session wrote.</param>
	/// <param name="output">The output of the command in the results.</param>
	/// <param name="expected">The problem that has to be reported.</param>
	[Theory]
	[InlineData("system-id: ABC123\r\n", "uname\r", "Linux", "The text the device sent still holds text that the rule 'system-id' replaces.")]
	[InlineData("$ ", "show serial: 1234\r", "Linux", "The text the session wrote still holds text that the rule 'serial' replaces.")]
	[InlineData("$ ", "uname\r", "Hardware UUID: 11111111-2222-3333-4444-555555555555", "The results of the live run still holds text that the rule 'hardware-id' replaces.")]
	[InlineData("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIOMqqnkVzrm0SdG6UOoqKLsabgH5C9okWi0dh2l9GKJl\r\n", "uname\r", "Linux", "The text the device sent still holds text that the rule 'host-key' replaces.")]
	[InlineData("snmp-server community public RO\r\n", "uname\r", "Linux", "The text the device sent is changed by the configuration rules of the secret masker.")]
	public void Problems_ALeftover_IsReportedInThePartWhereItStands(string read, string written, string output, string expected)
	{
		// Arrange
		SessionRecording recording = Recording(new Guid(LINUX_ID), read, written);

		// Act
		IReadOnlyList<string> problems = FixtureChecks.Problems(RecordedPlatforms.Linux, recording, [Result(output)]);

		// Assert
		Assert.Contains(expected, problems);
	}

	/// <summary>Verifies that a secret literal of the lab login is reported in what the device sent, and that the mask in its place is not.</summary>
	[Fact]
	public void Problems_ALabPassword_IsReportedUnlessMasked()
	{
		// Arrange
		Guid id = RecordedFixtures.SessionId("nokia-srl");
		SessionRecording leaked = Recording(id, "login NokiaSrl1! accepted\r\n", "info\r");
		SessionRecording masked = Recording(id, "login ******** accepted\r\n", "info\r");

		// Act
		IReadOnlyList<string> leakedProblems = FixtureChecks.Problems(RecordedPlatforms.NokiaSrl, leaked, [Result("ok")]);
		IReadOnlyList<string> maskedProblems = FixtureChecks.Problems(RecordedPlatforms.NokiaSrl, masked, [Result("ok")]);

		// Assert
		Assert.Contains("The text the device sent still holds a secret literal of the lab login.", leakedProblems);
		Assert.Empty(maskedProblems);
	}

	/// <summary>Verifies that a parsed value in the results is scanned like the output: a serial number in a record is reported.</summary>
	[Fact]
	public void Problems_ASerialInAParsedValue_IsReported()
	{
		// Arrange
		SessionRecording recording = Recording(new Guid(LINUX_ID), "$ ", "uname\r");
		RecordedRecord record = new(new Dictionary<string, string> { ["detail"] = "serial: ZX81-ABC" }, new Dictionary<string, IReadOnlyList<string>>());
		RecordedResult result = Result("Linux") with { Parsed = [record] };

		// Act
		IReadOnlyList<string> problems = FixtureChecks.Problems(RecordedPlatforms.Linux, recording, [result]);

		// Assert
		Assert.Equal(["The results of the live run still holds text that the rule 'serial' replaces."], problems);
	}

	private static RecordedResult Result(string output) => new("uname", output, "$ ", Failed: false, FailureMatch: null, Parsed: null, ParseError: null);

	private static SessionRecording Recording(Guid id, string read, string written) => new()
	{
		Session = new TranscriptSessionInfo { SessionId = id, DeviceType = "linux" },
		Entries =
		[
			new TranscriptEntry(TimeSpan.FromMilliseconds(5), TranscriptDirection.Read, read),
			new TranscriptEntry(TimeSpan.FromMilliseconds(9), TranscriptDirection.Write, written),
			new TranscriptEntry(TimeSpan.FromMilliseconds(15), TranscriptDirection.Close, null),
		],
	};
}
