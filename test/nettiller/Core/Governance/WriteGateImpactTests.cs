// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of what a refusal of the session write gate says about the device: its <see cref="NetTillerException.DeviceStateImpact"/> and its fixed text. A refusal reports the impact of what was written before it (the commands that ran on
/// the session before it, the lines of a configuration send that stay or were taken back), and its text follows that impact.
/// </summary>
/// <remarks>
/// The first three tests are one for each case that was imprecise: a command that the client refuses in a batch after earlier commands ran, a refused line that only looks like a commit, and the text after a discard that the device
/// confirmed. The tests after them pin every other refusal, so a change of an impact or of a text of one of them is deliberate: a command that is refused after a command of the caller ran on the same session reports
/// <see cref="DeviceStateImpact.Unknown"/> for every caller (a client batch, a caller-defined operation, a held session), and one that is refused before any ran, or after planned ones only, reports <see cref="DeviceStateImpact.None"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WriteGateImpactTests
{
	private const string DENIED_CODE = "gate.readonly";

	private const string NOTHING_WRITTEN = "The write was refused by the session write gate (reason code: gate.readonly). None of its text was written to the device.";

	private const string PARTLY_APPLIED = "A configuration line was refused by the session write gate (reason code: gate.readonly). The lines before it had already been written to the device, so the change may be partly applied: read the device configuration before retrying it or rolling it back.";

	private const string NOTHING_APPLIED = "A configuration line was refused by the session write gate (reason code: gate.readonly). The lines before it had been written to the device, but the cleanup of the send left the device without any of them, so nothing of this send is applied.";

	private const string COMMANDS_RAN = "A command was refused by the session write gate (reason code: gate.readonly). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.";

	private static readonly string[] _batch = ["uname -r", "reload"];

	// A platform that drops what it staged when the session leaves configuration mode is left only after a commit, so a send that is to be taken back on such a platform asks for one.
	private static readonly ConfigOptions _commitAfter = new() { CommitAfter = true };

	// The discard of a rejected send needs the commit that it is the alternative to, and a pattern of the caller that names a rejected line.
	private static readonly ConfigOptions _discardOnError = new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "error:" };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>A gate that refuses a write when it is asked about that one text alone: the last guard of a configuration send, and every command of a batch. A request that holds more than one write (the whole list of a send) is allowed.</summary>
	/// <param name="text">The text to refuse.</param>
	private sealed class RefusingGate(string text) : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Count == 1 && request.Writes[0].Text == text ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}

	/// <summary>A gate that refuses every write it is asked about.</summary>
	private sealed class DenyingGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Deny(DENIED_CODE));
	}

	private async Task<(DeviceSession Session, TDevice Device)> OpenAsync<TDevice>(string deviceType, TDevice device, Func<TDevice, ScriptedDeviceTransport> attach, string refusedText)
	{
		DeviceSession session = await TestSessions.OpenAsync(attach(device), TestSessions.Options(deviceType, _time, writeGate: new RefusingGate(refusedText)));
		return (session, device);
	}

	#region The three imprecise cases

	/// <summary>
	/// Verifies that a command that the gate refuses in a batch, after earlier commands ran, reports the impact of what ran: the earlier commands may have changed the device, so the refusal is not one that left it untouched.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ClientRig.Target, _batch, cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
		Assert.False(refusal.IsRetriable);
	}

	/// <summary>
	/// Verifies that a refused line that only looks like a commit is judged as the line it was asked as: it was never written, so it committed nothing, and the device holds what the lines before it left. On a platform whose
	/// candidate is private to the session, and is dropped when the session leaves configuration mode, that is nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesACommitLookingLine_ClassifiesItByTheKindTheGateWasAsked()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the text of a refusal follows its impact after a discard that the device confirmed: the lines before the refused one were written and taken back, so the device holds none of them and the text does not say
	/// that the change may be partly applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_AfterAConfirmedDiscard_TheRefusalSaysThatNothingIsApplied()
	{
		// Arrange
		(DeviceSession session, JunosScript device) = await OpenAsync("juniper_junos", new JunosScript(), script => script.Attach(_time), "set system host-name lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set system host-name lab1", "set system host-name lab2"], _discardOnError, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_APPLIED, refusal.Message);
		Assert.Empty(device.Candidate);
	}

	#endregion

	#region The refusals of commands and writes, by what ran before them

	#endregion

	#region The refusal as it is made

	/// <summary>
	/// Verifies the fixed text and the impact of every refusal that <see cref="SessionWriteGates.Refusal"/> makes: the text follows what was written before the refused write and what the session could tell of the device, and the
	/// reason code is the only thing in it.
	/// </summary>
	/// <param name="earlierLinesWritten">Whether lines of the same send were already written.</param>
	/// <param name="impact">What the refusal left of the device, or <see langword="null"/> for the default.</param>
	/// <param name="expectedImpact">The impact the exception reports.</param>
	/// <param name="expectedMessage">The text of the exception.</param>
	[Theory]
	[InlineData(false, null, DeviceStateImpact.None, NOTHING_WRITTEN)]
	[InlineData(false, DeviceStateImpact.None, DeviceStateImpact.None, NOTHING_WRITTEN)]
	[InlineData(true, null, DeviceStateImpact.Unknown, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.Unknown, DeviceStateImpact.Unknown, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.Changed, DeviceStateImpact.Changed, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.None, DeviceStateImpact.None, NOTHING_APPLIED)]
	public void Refusal_FollowsWhatWasWrittenAndTheImpact(bool earlierLinesWritten, DeviceStateImpact? impact, DeviceStateImpact expectedImpact, string expectedMessage)
	{
		// Arrange
		CommandPolicyDecision denial = CommandPolicyDecision.Deny(DENIED_CODE);

		// Act
		DeviceUnsupportedException refusal = SessionWriteGates.Refusal(denial, earlierLinesWritten, impact);

		// Assert
		Assert.Equal(expectedImpact, refusal.DeviceStateImpact);
		Assert.Equal(expectedMessage, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
	}

	/// <summary>
	/// Verifies the refusal of a command that follows commands that ran before it: the impact is <see cref="DeviceStateImpact.Unknown"/>, and the text names the reason code and nothing else.
	/// </summary>
	[Fact]
	public void RefusalAfterEarlierCommands_ReportsUnknownWithFixedText()
	{
		// Arrange
		CommandPolicyDecision denial = CommandPolicyDecision.Deny(DENIED_CODE);

		// Act
		DeviceUnsupportedException refusal = SessionWriteGates.RefusalAfterEarlierCommands(denial);

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
		Assert.False(refusal.IsRetriable);
	}

	/// <summary>
	/// Verifies the argument check of the refusal of a command that follows commands that ran.
	/// </summary>
	[Fact]
	public void RefusalAfterEarlierCommands_RejectsANullDenial() => Assert.Throws<ArgumentNullException>(() => SessionWriteGates.RefusalAfterEarlierCommands(null!));

	/// <summary>
	/// Verifies that a rejected send, where the device printed an error for a line that was written, counts that line when it looks for a commit, and that a send that stopped at a line that was never written does not: a line that
	/// the gate refused committed nothing.
	/// </summary>
	/// <param name="rejectedLineWritten">Whether the line at the index was written.</param>
	/// <param name="expected">Whether a commit command counts as written.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public void RejectedSend_CommitLineSent_CountsTheLineAtTheIndexOnlyWhenItWasWritten(bool rejectedLineWritten, bool expected)
	{
		// Arrange
		RejectedSend send = new(["hostname lab1", "commit"], 1, DiscardConfirmed: true, DiscardFailed: false, RejectionCleanup.Left) { RejectedLineWritten = rejectedLineWritten };

		// Act
		bool committed = send.CommitLineSent;

		// Assert
		Assert.Equal(expected, committed);
	}

	/// <summary>
	/// Verifies that a commit line before the line at the index counts whether or not the line at the index was written.
	/// </summary>
	/// <param name="rejectedLineWritten">Whether the line at the index was written.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RejectedSend_CommitLineSent_AlwaysCountsTheLinesBeforeTheIndex(bool rejectedLineWritten)
	{
		// Arrange
		RejectedSend send = new(["commit", "hostname lab1"], 1, DiscardConfirmed: true, DiscardFailed: false, RejectionCleanup.Left) { RejectedLineWritten = rejectedLineWritten };

		// Act
		bool committed = send.CommitLineSent;

		// Assert
		Assert.True(committed);
	}

	#endregion
}
