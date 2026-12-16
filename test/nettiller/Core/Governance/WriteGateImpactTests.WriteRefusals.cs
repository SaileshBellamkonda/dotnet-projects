// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class WriteGateImpactTests
{
	#region The refusals of commands and writes, by what ran before them

	/// <summary>
	/// Verifies, for every entry that hands one write to the gate, that a write that the gate refuses first on its session keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write: no command of the caller ran
	/// before it, and only the refusal of a command that follows a command that ran says that earlier commands ran.
	/// </summary>
	/// <param name="member">The member that hands the write over: the command that enters configuration mode, the save, a raw write, a commit (with a comment, and built by a driver), or a single command that a client sends.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("EnterConfigModeAsync")]
	[InlineData("SaveConfigAsync")]
	[InlineData("WriteAsync")]
	[InlineData("CommitAsync")]
	[InlineData("CommitWithAsync")]
	[InlineData("SendCommandAsync")]
	public async Task AnEntryThatHandsOneWriteToTheGate_WhenTheGateRefusesIt_KeepsNoneAndTheTextOfAWrite(string member)
	{
		// Arrange and act
		DeviceUnsupportedException refusal = await RefuseAsync(member);

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	private async Task<DeviceUnsupportedException> RefuseAsync(string member)
	{
		if (member == "SendCommandAsync")
		{
			using ClientRig rig = new(writeGate: new DenyingGate());
			return await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));
		}

		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new DenyingGate()));
		Func<Task> write = member switch
		{
			"EnterConfigModeAsync" => () => session.EnterConfigModeAsync("configure terminal", Ct),
			"SaveConfigAsync" => () => session.SaveConfigAsync(null, null, null, Ct),
			"WriteAsync" => () => session.WriteAsync("show clock\n", Ct),
			"CommitAsync" => () => session.CommitAsync("ticket 42", Ct),
			"CommitWithAsync" => () => session.CommitWithAsync(static (_, _) => ValueTask.FromResult(string.Empty), "ticket 42", null, Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(member), member, "No call for this member."),
		};
		return await Assert.ThrowsAsync<DeviceUnsupportedException>(write);
	}

	/// <summary>
	/// Verifies that a refusal of the whole configuration list, before a line is written, keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheWholeListIsRefused_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		WholeListRefusingGate gate = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: gate));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "reload"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>A gate that refuses a request that holds more than one write, which is the whole list of a send, and allows a single write.</summary>
	private sealed class WholeListRefusingGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Count > 1 ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}

	/// <summary>
	/// Verifies that the last guard, refusing the first line, keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write: nothing of the send was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesTheFirstLine_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "hostname lab1");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "description uplink"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a refused first line that looks like a commit keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesACommitLookingFirstLine_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["commit", "hostname lab1"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that when the lines before a refused line stay on the device (a platform that keeps what it accepted, and no discard), the refusal keeps the impact <see cref="DeviceStateImpact.Changed"/> and the text that says that the
	/// change may be partly applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLinesBeforeTheRefusedLineStay_KeepsChangedAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "description uplink");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "description uplink"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["hostname lab1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a refused line that looks like a commit, on a platform whose lines before it stay, is still <see cref="DeviceStateImpact.Changed"/> with the partly applied text: the refusal changes nothing about those lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLinesBeforeARefusedCommitLookingLineStay_KeepsChangedAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["hostname lab1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a commit line that was written before the refused line still leaves it unknown whether the lines before the refused one are held: the earlier commit may have made them live, so the refusal keeps the impact
	/// <see cref="DeviceStateImpact.Unknown"/> and the partly applied text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenACommitLineWasWrittenBeforeTheRefusedLine_KeepsUnknownAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "hostname lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit", "hostname lab2"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that the text of a refusal after a candidate that the session dropped when it left configuration mode says that nothing is applied too, as it does after a discard: the text follows the impact whatever took the lines back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateIsDroppedWithTheMode_TheRefusalSaysThatNothingIsApplied()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "hostname lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "hostname lab2"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_APPLIED, refusal.Message);
		Assert.Empty(device.Candidate);
	}

	#endregion
}
