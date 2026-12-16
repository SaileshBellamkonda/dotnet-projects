// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class CandidateDiscardTests
{
	#region Connection-wide echo verification off

	private const string STALE_PROMPT = "netops@junos1# ";

	private const string DIRTY_DIFF_REPLY = "show | compare\r\n[edit]\r\n+  set system ntp server 9.9.9.9\r\n\r\n[edit]\r\nnetops@junos1# ";

	private const string CLEAN_DIFF_REPLY = "show | compare\r\n\r\n[edit]\r\nnetops@junos1# ";

	/// <summary>Registers a reply to the probe that starts with a prompt left over from an earlier command, and delivers the real reply a little later.</summary>
	private static void ScriptStaleProbe(ScriptedDeviceTransport transport, string realReply) =>
		transport.On("show | compare\n", [new ScriptChunk(STALE_PROMPT), new ScriptChunk(realReply, TimeSpan.FromMilliseconds(50))]);

	private async Task<DeviceSession> OpenWithoutEchoVerificationAsync(ScriptedDeviceTransport transport) =>
		await TestSessions.OpenAsync(transport, TestSessions.Options("juniper_junos", _time, verifyCommandEchoOverride: false));

	/// <summary>
	/// Verifies that the probe cannot be fooled by a stale prompt when the connection-wide echo verification is off: the engine would end the read at the prompt that was left over,
	/// find nothing after it and take the candidate for clean, although the real reply, which arrives later, lists another administrator's lines.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAndAStalePrompt_ReadsTheRealReply()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool clean = await session.RunDriverAsync(session.Driver.IsCandidateCleanAsync, Ct);

		// Assert
		Assert.False(clean);
		Assert.Equal(string.Empty, await session.ReadAsync(Ct));
	}

	/// <summary>
	/// Verifies that a candidate that really is clean still reads as clean behind a stale prompt, and that the whole reply is consumed: nothing is left for the next command to read.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAStalePromptAndACleanCandidate_ReadsItAsCleanAndLeavesNothingBehind()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, CLEAN_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool clean = await session.RunDriverAsync(session.Driver.IsCandidateCleanAsync, Ct);

		// Assert
		Assert.True(clean);
		Assert.Equal(string.Empty, await session.ReadAsync(Ct));
	}

	/// <summary>
	/// Verifies that a device that never echoes the probe does not read as clean either: the probe fails, and a caller treats a failed probe as a candidate that is not known to be clean.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAndNoEcho_Fails()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		transport.On("show | compare\n", STALE_PROMPT);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act and assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.RunDriverAsync((context, token) => session.Driver.IsCandidateCleanAsync(context, token), Ct));
	}

	/// <summary>
	/// Verifies that the discard is not confirmed by a probe that a stale prompt cut short: the device rejects the discard command and the candidate still holds the lines, and
	/// the result must be <see langword="false"/>.
	/// </summary>
	[Fact]
	public async Task DiscardCandidateAsync_WithEchoVerificationOffAndAStalePrompt_DoesNotConfirmADiscardThatDidNotHappen()
	{
		// Arrange
		JunosScript device = new() { RejectRollback = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool confirmed = await session.RunDriverAsync(session.Driver.DiscardAsync, Ct);

		// Assert
		Assert.False(confirmed);
		Assert.Equal(["rollback 0"], device.Rollbacks);
	}

	/// <summary>
	/// Verifies the effect on a whole send: another administrator's pending lines are still found behind a stale prompt, so the send is refused before its first line is written
	/// instead of going on to stage the lines into a candidate that a later discard would empty.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithEchoVerificationOffAndAStalePrompt_StillRefusesADirtyCandidate()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Contains("already holds uncommitted changes", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set system ntp server 10.0.0.1\n", transport.Writes);
	}

	#endregion
}
