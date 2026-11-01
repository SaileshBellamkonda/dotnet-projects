// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// Tests of what the engine reports about a send on SR Linux, whose private candidate outlives the session and is discarded by the engine: how many of the lines the device still holds after a rejected
/// line, and how many lines a session has written.
/// </summary>
/// <remarks>
/// The device is the SR Linux script with the platform description of the product; the expectations follow from the candidate model of the description and not from a counter the driver keeps.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class NokiaSrlCandidateModelTests
{
	private const string LINE_OK = "set / interface ethernet-1/1 admin-state disable";

	private const string LINE_BAD = "set / bogus-path foo";

	private const string LINE_NEVER = "set / never sent";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies on SR Linux that a rejected line with a commit requested makes the engine discard the whole candidate, so the device holds none of the lines of the send, and
	/// the line the device rejected is the one that the exception names.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedWithCommit_RetainsNoLine()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add(LINE_BAD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Commits);
		Assert.DoesNotContain(LINE_NEVER + "\n", transport.Writes);
	}

	/// <summary>
	/// Verifies on SR Linux, when no commit is requested, that the session stays in the candidate and the lines before the rejected one are still pending, so the count is the index of the rejected
	/// line (the engine discards them when the session leaves the candidate).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedWithoutCommit_RetainsTheLinesBeforeIt()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add(LINE_BAD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_OK, LINE_BAD], null, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal([LINE_OK], device.Candidate);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies on SR Linux that the lines of a send are counted as they are written, the count includes the line the device rejected, and it does not include a line that was never written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CountsTheLinesItWrote()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add(LINE_BAD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], new ConfigOptions { CommitAfter = true }, Ct);
		int afterTwoLines = session.ConfigLinesSent;
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(2, afterTwoLines);
		Assert.Equal(2, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies on SR Linux that a session that cannot enter the candidate has written no line, and the count of the earlier send does not stay behind.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateCannotBeEntered_CountsNoLine()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], new ConfigOptions { CommitAfter = true }, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		transport.OnRegex("^enter candidate private[^\n]*", static match => [new ScriptChunk(match.Value + "\r\n")]);

		// Act
		_ = await Assert.ThrowsAnyAsync<DeviceReadException>(() => session.SendConfigAsync([LINE_OK], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}
}
