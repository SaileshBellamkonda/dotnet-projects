// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Options for sending configuration, plus save and commit.
/// </summary>
/// <remarks>
/// <para>
/// Passed to <see cref="DeviceSession.SendConfigAsync"/> and <see cref="INetTillerClient.SendConfigAsync"/>; <see langword="null"/> means the defaults. The defaults
/// enter and leave configuration mode around the lines and neither save nor commit. <see cref="ErrorPattern"/> defaults to <see langword="null"/>, which detects a
/// rejected line with the sending driver's own <see cref="DeviceDriver.DefaultErrorPattern"/> (empty on four
/// platform families whose replies cannot be bound reliably: <c>linux</c>, <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c>). A send with lines and
/// no pattern of its own to a platform without a default is refused with a <see cref="DeviceUnsupportedException"/> before anything is written, because a rejected line would
/// read as accepted: pass a pattern of your own that matches what the platform prints for a rejected line, or an empty string to accept that detection is off (the same precedent
/// as <see cref="EchoBypassPattern"/>). A pattern of your own also overrides the driver's default where it has one.
/// </para>
/// <para>
/// The record is immutable, and a negative <see cref="ReadTimeout"/> or <see cref="CommitTimeout"/> throws an <see cref="ArgumentOutOfRangeException"/> where it is
/// assigned. Options that the platform cannot honor, such as <see cref="DiscardCandidateOnError"/> where the driver cannot discard its candidate, are refused with a
/// <see cref="DeviceUnsupportedException"/> before anything is written; <see cref="SaveAfter"/> on a platform that needs a commit to persist and has no save command is one of them, with or without
/// <see cref="CommitAfter"/>, because the commit is what persists there. On a platform that needs a commit to persist and has a save command, <see cref="SaveAfter"/> on a send of lines without <see cref="CommitAfter"/> is another one,
/// because the save would not hold those lines (a commit line among them does not count). A save in a send without
/// lines is accepted, except on a session that wrote lines in an earlier call and has not committed or dropped them:
/// the save would not hold those either. A change that a platform with a commit model would lose or leave pending
/// because it is not
/// committed is refused with a <see cref="DeviceConfigException"/> by <see cref="INetTillerClient.SendConfigAsync"/> and by the workflow configuration steps, before a
/// session is opened; a <see cref="DeviceSession"/> used directly does not run that check. Configuration lines can carry secrets, so failures do not quote them.
/// </para>
/// </remarks>
public sealed record ConfigOptions
{
	/// <summary>Gets whether to enter configuration mode before sending.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool EnterConfigMode { get; init; } = true;

	/// <summary>Gets whether to exit configuration mode afterwards.</summary>
	/// <value><see langword="true"/> by default. A send whose commit the device refuses or declines leaves the mode whatever this says.</value>
	public bool ExitConfigMode { get; init; } = true;

	/// <summary>Gets the maximum time to wait for the echo of each configuration line, and again for its reply.</summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the configured default (<see cref="NetTillerOptions.ConfigReadTimeout"/>, 15 s unless
	/// configured). <see cref="TimeSpan.Zero"/> waits without a limit, like a zero read timeout; a connection-wide read timeout override
	/// (<see cref="DeviceConnectionOptions.ReadTimeoutOverride"/>) takes precedence over this value.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative; <see cref="ArgumentException.ParamName"/> is <c>ReadTimeout</c>. It is refused when it is set, because a negative wait would otherwise fail after the first line is on the device.</exception>
	public TimeSpan? ReadTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(ReadTimeout));
			}

			field = value;
		}
	}

	/// <summary>Gets whether to strip the prompt from the returned output.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool StripPrompt { get; init; }

	/// <summary>Gets the command that enters configuration mode; driver default when <see langword="null"/>.</summary>
	/// <value>A single-line command without control characters other than a tab, or <see langword="null"/>. A send with any other value is refused before anything is written (<see cref="ArgumentException"/>).</value>
	public string? ConfigModeCommand { get; init; }

	/// <summary>Gets whether to verify each command echo.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool VerifyCommandEcho { get; init; } = true;

	/// <summary>Gets the regular expression detecting configuration errors in the output.</summary>
	/// <value>
	/// A regular expression, or <see langword="null"/> (the default) to use the sending driver's <see cref="DeviceDriver.DefaultErrorPattern"/>; a send with lines is refused before anything is written
	/// (<see cref="DeviceUnsupportedException"/>) when the driver has none. An explicit empty string turns detection off on purpose, the same precedent as <see cref="EchoBypassPattern"/>.
	/// </value>
	public string? ErrorPattern { get; init; }

	/// <summary>Gets the text that also ends the reply to a line when the output ends with it.</summary>
	/// <value>Literal text, not a regular expression; blanks after it are ignored. <see langword="null"/> or an empty string for none. Defaults to <c>#</c>.</value>
	public string? PromptSuffix { get; init; } = "#";

	/// <summary>Gets the regular expression of the lines that switch command echo verification off; <see langword="null"/> uses the built-in rule: a line that starts with the word <c>banner</c> followed by a space.</summary>
	/// <value>
	/// <see langword="null"/> (the default) for the built-in rule, an empty string so that no line switches verification off, or a regular expression that replaces the built-in rule.
	/// </value>
	/// <remarks>
	/// <para>
	/// The first matching line switches verification off from that line to the end of the set; the lines in front of it are verified as usual. This holds even when
	/// <see cref="DeviceConnectionOptions.VerifyCommandEchoOverride"/> asks for verification. Without verification the reply to each line is read up to the configuration prompt. The built-in rule is
	/// case-sensitive and does not allow white space in front of the word <c>banner</c>. A pattern of your own is searched anywhere in each line as the caller wrote it, is case-sensitive unless it says
	/// otherwise, is used exactly as given (white space included), and is not combined with the built-in rule.
	/// </para>
	/// <para>
	/// A pattern that is not a valid regular expression fails the send with a <see cref="DeviceReadException"/> before any configuration line is written. The message does not quote the pattern.
	/// </para>
	/// </remarks>
	public string? EchoBypassPattern { get; init; }

	/// <summary>Gets whether to save the configuration after a successful send.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>On a platform that needs a commit to persist and has no save command, a <see cref="DeviceSession"/> used directly does not refuse a send without <see cref="CommitAfter"/> before it writes: the lines are written, and the save then fails.</remarks>
	public bool SaveAfter { get; init; }

	/// <summary>Gets whether to commit after a successful send (platforms with a commit model).</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// Once the commit completed, a failure of a later step of the same send (leaving configuration mode, <see cref="SaveAfter"/>) is raised as
	/// <see cref="DeviceCommitOutcomeUnknownException"/> with <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/> set: the change is
	/// on the device, so verify it instead of retrying or rolling back.
	/// </remarks>
	public bool CommitAfter { get; init; }

	/// <summary>Gets whether to discard the candidate configuration when the send fails before the commit, on a platform with a shared candidate configuration.</summary>
	/// <value>
	/// <see langword="false"/> by default. A send with <see langword="true"/> is refused before anything is written unless <see cref="CommitAfter"/> is set,
	/// <see cref="ExitConfigMode"/> is on, <see cref="ErrorPattern"/> names a pattern of its own (a rejected line is detected only through it; this option does not
	/// fall back to <see cref="DeviceDriver.DefaultErrorPattern"/> for a discard, so a <see langword="null"/> or empty <see cref="ErrorPattern"/> is refused here too),
	/// there is at least one line, no line is a commit command, and the platform can discard its candidate (Junos and PAN-OS); the refusal is a <see cref="DeviceUnsupportedException"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// Junos and PAN-OS keep the uncommitted lines in a candidate configuration that all administrators share, and it outlives the session: lines left pending there
	/// are activated by any later commit, by anyone. <see cref="AutomaticRollback"/> discards them on its own where the candidate is clean; this option is the strict form of it,
	/// which refuses a send instead of leaving the lines of a failed one behind. With this option the session first reads the
	/// candidate and <b>refuses the send with a <see cref="DeviceUnsupportedException"/> when it already holds
	/// uncommitted changes</b>: no line is written (configuration mode was entered and the candidate read), <see cref="DeviceSession.ConfigLinesSent"/> stays <c>0</c>, and nothing is discarded, so another administrator's
	/// pending lines are never touched. When the candidate is clean and a line is then rejected by <see cref="ErrorPattern"/>, the driver discards the candidate
	/// and confirms that it is clean again, before the session leaves configuration mode and the
	/// <see cref="DeviceConfigException"/> is thrown; <see cref="DeviceConfigException.RetainedLineCount"/> is then <c>0</c>: the leading lines the device is still expected to hold, as far as the driver knows. A discard that could not be
	/// confirmed leaves the count at the number of lines that came before the rejected one, and a discard that failed midway leaves it <see langword="null"/>. So does a send that holds a
	/// commit command among its lines, which is why the option refuses such a send before anything is written (the commit would make the earlier lines live, and a candidate that
	/// reads clean afterwards would prove nothing about them). The reads of the candidate and the discard always wait for the echo of their command, whatever
	/// <see cref="DeviceConnectionOptions.VerifyCommandEchoOverride"/> says, because an empty reply is what reads as clean.
	/// </para>
	/// <para>
	/// What the option does not cover: a timeout, a lost prompt, a closed connection, an output limit, and a commit whose outcome is unknown
	/// (<see cref="DeviceCommitOutcomeUnknownException"/>) never discard anything, because the state of the device is not known (the commit may have been
	/// applied); the cancellation of the call does not either. A commit that the device refuses (a <see cref="DeviceConfigException"/> without a
	/// <see cref="DeviceConfigException.LineIndex"/>) discards the candidate when the lines still read as pending, with the same count; a reply without the success
	/// marker does not prove that nothing was applied, so a candidate that reads as clean afterwards is not reported as discarded. Another administrator who changes the candidate between the read of the candidate and the discard has that change discarded
	/// too; the shared candidate has no lock.
	/// </para>
	/// <para>
	/// <b>The commands that read and discard the candidate are unverified against real devices</b> (the repository records none): they are exercised against
	/// scripted transcripts only. A device that answers them differently makes the send refuse (a reply that is not empty reads as a dirty candidate) or the
	/// discard stay unconfirmed, never silently succeed. See the driver's remarks for the commands.
	/// </para>
	/// </remarks>
	public bool DiscardCandidateOnError { get; init; }

	/// <summary>Gets whether a platform that rolls back failed sends by itself (<see cref="DeviceDriver.RollsBackFailedSends"/>: Junos, PAN-OS) does so for this send.</summary>
	/// <value><see langword="true"/> by default. <see langword="false"/> leaves the lines of a failed send pending in the candidate; it changes nothing on any other platform.</value>
	/// <remarks>
	/// <para>
	/// The rollback is the discard of <see cref="DiscardCandidateOnError"/>, armed by the engine. It applies to a send with <see cref="CommitAfter"/>, <see cref="EnterConfigMode"/> and
	/// <see cref="ExitConfigMode"/> on, at least one line and no commit command among the lines, and only when the candidate reads as clean before the first line. Any other send is
	/// sent as with the option off: a candidate that holds changes, or that cannot be read, is never discarded and never refuses the send. The session reads the candidate in
	/// configuration mode before the first line, so such a send writes an Enter and the command that shows the difference ahead of its lines; a read that gets no answer fails the send
	/// before any line is written.
	/// </para>
	/// <para>
	/// A rejected line (detected through <see cref="ErrorPattern"/>, or through <see cref="DeviceDriver.DefaultErrorPattern"/> when it is <see langword="null"/>; an empty string detects
	/// none), a line the write gate refuses, and a commit that the device refuses discard the candidate; <see cref="DeviceConfigException.RetainedLineCount"/> is <c>0</c> when the
	/// discard is confirmed. A refused commit that left nothing pending is not reported as discarded, and the count stays <see langword="null"/>. A timeout, a lost prompt, a closed
	/// connection, an output limit, a cancellation and a commit whose outcome is unknown discard nothing. Another administrator who changes the candidate after it was read has that
	/// change discarded too; the shared candidate has no lock.
	/// </para>
	/// </remarks>
	public bool AutomaticRollback { get; init; } = true;

	/// <summary>Gets an optional commit comment.</summary>
	/// <value>A comment, or <see langword="null"/>.</value>
	public string? CommitComment { get; init; }

	/// <summary>Gets the maximum time to wait for the device to finish the commit that <see cref="CommitAfter"/> requests.</summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the driver default (120 seconds on every built-in commit driver).
	/// <see cref="TimeSpan.Zero"/> waits without a limit, like a zero read timeout; a connection-wide read timeout override
	/// (<see cref="DeviceConnectionOptions.ReadTimeoutOverride"/>) takes precedence over this value.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative; <see cref="ArgumentException.ParamName"/> is <c>CommitTimeout</c>.</exception>
	/// <remarks>
	/// <para>
	/// The wait applies to each reply of the commit dialog after the commit line is written (the progress bar of a PAN-OS commit job,
	/// the prompt after a Junos or VyOS commit). When it elapses, the commit outcome is unknown: the session throws
	/// <see cref="DeviceCommitOutcomeUnknownException"/> instead of a read timeout, because the commit may still complete on the device. Raise the
	/// value for large configurations rather than retrying. It does not bound entering configuration mode or sending the lines
	/// (<see cref="ReadTimeout"/>).
	/// </para>
	/// </remarks>
	public TimeSpan? CommitTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(CommitTimeout));
			}

			field = value;
		}
	}

	/// <summary>Gets whether to plan the send without writing it.</summary>
	/// <value><see langword="false"/> by default: the lines are sent.</value>
	/// <remarks>
	/// <para>
	/// A dry run goes through everything that comes before the first write and stops there. The request is checked as for a real send (<see cref="DeviceSession.SendConfigAsync"/> runs the input checks, and
	/// <see cref="INetTillerClient.SendConfigAsync"/> also refuses a change that would not persist), the write gate of the session (<see cref="DeviceConnectionOptions.WriteGate"/>) is asked about the whole list, the
	/// configuration-mode command of the caller, the commit and the save included, and a command policy of the client (<see cref="ICommandPolicy"/>) judges the text before a session is opened. A gate or a policy that denies the
	/// send denies the dry run, with the same refusal. Then the call returns: configuration mode is not entered, no line is written, nothing is committed or saved, the candidate configuration is not read
	/// (<see cref="DiscardCandidateOnError"/> has nothing to discard), and <see cref="DeviceSession.ConfigLinesSent"/> stays <c>0</c>.
	/// </para>
	/// <para>
	/// The result has <see cref="ConfigResult.IsDryRun"/> set and <see cref="ConfigResult.PlannedLines"/> lists the configuration lines that a real send would have written, each as the gate was asked about it: without the white
	/// space at its end and without the line terminator. The configuration-mode command, the commit and the save are not lines of the list and are not part of it. The output is empty, and <see cref="ConfigResult.Saved"/> and
	/// <see cref="ConfigResult.Committed"/> are <see langword="false"/> whatever <see cref="SaveAfter"/> and <see cref="CommitAfter"/> say.
	/// </para>
	/// <para>
	/// A dry run through the <see cref="INetTillerClient"/> still opens a session: it takes a lease, passes the connection checks, logs in, and enters enable mode when a secret is configured, because the client does that before the
	/// send runs. Those lines are the engine's and not the caller's. The audit records it as a successful operation of its kind, with the count of its lines, and marks the event (<see cref="AuditEvent.IsDryRun"/>) so that
	/// a reader of the trail can tell the plan from a change. A send that has nothing of the caller to write (no line, no configuration-mode command of the caller, no commit, no save) is not shown to the write gate, planned or not.
	/// </para>
	/// </remarks>
	public bool DryRun { get; init; }
}
