// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device rejected configuration (the error pattern matched the output).
/// </summary>
/// <remarks>
/// <para>
/// Raised in four situations: the device rejected a configuration line (the error pattern of <see cref="ConfigOptions.ErrorPattern"/> matched the reply, and the session
/// stops at that line, leaves configuration mode, and throws), the device refused a commit or a save, the reply to a configuration retrieval reads as an error instead of
/// a configuration (<see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/>), or, in <see cref="INetTillerClient.SendConfigAsync"/> and in the workflow
/// configuration steps, the driver refused before a session was opened a change that would not persist on a platform with a commit model
/// (<see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/>).
/// </para>
/// <para>
/// The message of a rejected line names only the number of the line, because a configuration line or the reply to it can hold a secret. <see cref="Command"/>,
/// <see cref="MatchedError"/>, and <see cref="Output"/> carry that text for a caller that decides to record it, and are as sensitive as the configuration itself unless the session redacts its output (<see cref="NetTillerOptions.RedactCommandOutput"/>). The
/// exception for a retrieval, and the one that <see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/> throws for a change that would not persist (it is built from a message
/// only), carry none of them; the exceptions for a commit or a save that the device refused do set <see cref="Command"/> and <see cref="Output"/>.
/// </para>
/// <para>
/// <see cref="LineIndex"/> says which line the device rejected, and <see cref="RetainedLineCount"/> how many of the leading lines it is still expected to hold, as far as the
/// driver knows. A platform with a shared candidate configuration can keep the lines that came before the rejected one pending, so a caller that undoes a failed send by
/// sending inverse lines itself must not undo more than those.
/// </para>
/// </remarks>
public class DeviceConfigException : NetTillerException
{
	private int? _retainedLineCount;

	/// <summary>Initializes a new instance of the <see cref="DeviceConfigException"/> class.</summary>
	public DeviceConfigException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConfigException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceConfigException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConfigException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceConfigException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the configuration line that was being sent when the error was detected.</summary>
	/// <value>A command line, or <see langword="null"/>.</value>
	public string? Command { get; init; }

	/// <summary>Gets the text that matched the error pattern.</summary>
	/// <value>Matched text, or <see langword="null"/>. On a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>), the whole lines that hold the match, redacted, or the mask when where the match is in the output is not known.</value>
	public string? MatchedError { get; init; }

	/// <summary>Gets the output collected up to the error.</summary>
	/// <value>Output text, or <see langword="null"/>.</value>
	public string? Output { get; init; }

	/// <summary>Gets the zero-based position, in the lines that were sent, of the configuration line the device rejected.</summary>
	/// <value>
	/// The index into the <c>commands</c> of the send; <see langword="null"/> when the failure is not a rejected line (a refused commit or save, a configuration
	/// retrieval that read as an error, a refused option).
	/// </value>
	/// <remarks>
	/// A send stops at the first rejected line, so the lines before <see cref="LineIndex"/> were accepted by the device and the lines after it were never
	/// written. It replaces guessing the rejected line from <see cref="Command"/>, which cannot tell a rejected line from a refused commit that names the same text.
	/// </remarks>
	public int? LineIndex { get; init; }

	/// <summary>Gets how many of the leading lines of the send the device is still expected to hold, as far as the driver knows, after the driver has cleaned up the rejection.</summary>
	/// <value>
	/// A count from <c>0</c> (the device holds none of the lines) to <see cref="LineIndex"/>; <see langword="null"/> when it is not known. On a platform whose candidate configuration
	/// is private to the session (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) it is the count at the moment of the rejection, and leaving configuration mode discards those lines.
	/// </value>
	/// <remarks>
	/// <para>
	/// The lines before the rejected one were accepted, and the count normally equals <see cref="LineIndex"/>: on a platform that applies a line as it is
	/// entered they are on the device, and on a shared candidate configuration (Junos, PAN-OS) they stay pending in it. On a platform whose candidate belongs to the session
	/// (<see cref="DeviceDriver.DiscardsUncommittedOnExit"/>: IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) the lines were accepted into that candidate and the count still names them, so a caller does not
	/// read it as "the change is live"; the count is the one at the moment of the rejection, and the driver discards the candidate when the session leaves configuration mode, so those
	/// lines are gone with it. Two cases lower the count. When the send discards on failure (<see cref="ConfigOptions.DiscardCandidateOnError"/>,
	/// or <see cref="ConfigOptions.AutomaticRollback"/> on Junos and PAN-OS) and the driver <b>confirmed</b> that it discarded the candidate configuration, the count is <c>0</c>. FortiOS holds the lines of an open <c>config</c> block until the block ends, and the driver leaves the block with
	/// <c>abort</c> after a rejection, which discards them: the count is the number of lines that came before the outermost block that was still open. The count is
	/// <see langword="null"/> when the driver could not establish it: an attempt to discard the candidate whose outcome is not known, or a discard that was confirmed although a
	/// line of the send is a commit command (which the option refuses before anything is written), an <c>abort</c> that did not leave the block, a FortiOS send that began inside a block
	/// that an earlier send had left open, or a FortiOS line that may be a block command in a shortened form (<c>conf</c>, <c>ed</c>, <c>en</c>).
	/// </para>
	/// <para>
	/// A direct caller that undoes a failed send by sending inverse lines itself must not undo more than these lines; the workflow configuration steps do not do that (they use the count only to
	/// decide whether the rollback lines of the request run, and send that list whole). The property is <see langword="null"/> on an exception that did not come from a rejected
	/// line (<see cref="LineIndex"/> is <see langword="null"/> then) and on one created outside the session engine unless the creator sets it, except that a refused commit
	/// whose lines were discarded and confirmed reports <c>0</c>.
	/// </para>
	/// </remarks>
	public int? RetainedLineCount
	{
		get => _retainedLineCount;
		init => _retainedLineCount = value;
	}

	/// <summary>Records what the driver established about the lines the device is still expected to hold, after the exception was created and before it is thrown.</summary>
	/// <param name="retainedLineCount">The count of leading lines the device is still expected to hold, or <see langword="null"/> when it is not known.</param>
	internal void RecordRetainedLineCount(int? retainedLineCount) => _retainedLineCount = retainedLineCount;
}
