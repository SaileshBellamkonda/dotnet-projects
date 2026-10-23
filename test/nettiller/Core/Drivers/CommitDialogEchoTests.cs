// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the commit dialog when the connection turns command echo verification off (<see cref="DeviceConnectionOptions.VerifyCommandEchoOverride"/> <see langword="false"/>):
/// the echo is then not read on its own, so it is the start of the text that the success marker and the end of the reply are searched in.
/// </summary>
/// <remarks>
/// The scripted transcripts follow a device that echoes the commit line; a comment that reads like the success marker of the platform is the input that must not make a
/// refused commit read as done.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitDialogEchoTests
{
	private static readonly string[] _junosLines = ["set system ntp server 10.0.0.1"];

	private static readonly string[] _panosLines = ["set deviceconfig system hostname fw1"];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(string deviceType, ScriptedDeviceTransport transport, bool? verifyCommandEchoOverride) =>
		await TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, verifyCommandEchoOverride: verifyCommandEchoOverride));

	/// <summary>
	/// Verifies that a comment that reads like the Junos success marker does not make a refused commit read as done when the echo is not verified: the echo is not part of the reply that is searched.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutEchoVerification_DoesNotTakeACommentForTheSuccessMarker()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("juniper_junos", transport, verifyCommandEchoOverride: false);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, new ConfigOptions { CommitAfter = true, CommitComment = "commit complete" }, Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment that reads like the PAN-OS success message does not make a failed commit job read as done when the echo is not verified.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWithoutEchoVerification_DoesNotTakeADescriptionForTheSuccessMarker()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("paloalto_panos", transport, verifyCommandEchoOverride: false);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_panosLines, new ConfigOptions { CommitAfter = true, CommitComment = "configuration committed successfully" }, Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the read does not end inside the echo: a comment whose text ends the read (a <c>#</c> at the end of a piece of the echo) is followed by the real reply, so a
	/// commit that succeeded reads as done. The echo arrives in two pieces here, as it can over a network.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutEchoVerification_ReadsPastAnEchoThatEndsLikeAPrompt()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("juniper_junos", transport, verifyCommandEchoOverride: false);
		transport.On(
			"commit comment \"CHG #123\"\n",
			[
				new ScriptChunk("commit comment \"CHG #"),
				new ScriptChunk("123\"\r\ncommit complete\r\n\r\n" + device.Prompt, TimeSpan.FromSeconds(1)),
			]);

		// Act
		ConfigResult result = await session.SendConfigAsync(_junosLines, new ConfigOptions { CommitAfter = true, CommitComment = "CHG #123" }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Contains("commit complete", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that does not echo the commit line at all is unaffected: a reply that only starts with the same word as the command (<c>commit complete</c> after
	/// <c>commit</c>) is a reply, not an echo.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutEchoVerification_KeepsAReplyThatStartsLikeTheCommand()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("juniper_junos", transport, verifyCommandEchoOverride: false);
		transport.On("commit\n", "commit complete\r\n\r\n" + device.Prompt);

		// Act
		ConfigResult result = await session.SendConfigAsync(_junosLines, new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
	}

	/// <summary>
	/// Verifies that a commit that succeeded still reads as done when the echo is not verified and the comment has ordinary text: the echo is removed from the reply and everything else is kept.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutEchoVerification_StillReportsASuccessfulCommit()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("juniper_junos", transport, verifyCommandEchoOverride: false);

		// Act
		ConfigResult result = await session.SendConfigAsync(_junosLines, new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
		Assert.Equal(_junosLines, device.Running);
	}

	/// <summary>
	/// Verifies that with echo verification on (the default) nothing changed: the same comment that reads like the marker is not in the reply either, because the echo is read on its own.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithEchoVerification_DoesNotTakeACommentForTheSuccessMarker()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await OpenAsync("juniper_junos", transport, verifyCommandEchoOverride: null);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, new ConfigOptions { CommitAfter = true, CommitComment = "commit complete" }, Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
	}
}
