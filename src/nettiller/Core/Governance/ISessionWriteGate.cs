// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Judges the exact text that a session is about to write for its caller, at the one place that knows it: the plug-in point for a read-only mode, a deny list of dangerous commands, or a change window that also covers what runs
/// on a leased session and inside the steps and activities of the product.
/// </summary>
/// <remarks>
/// <para>
/// Register a gate with <c>AddSessionWriteGate</c> on the governance builder (<see cref="GovernanceBuilderExtensions"/>); it is opt-in, and a container without one asks nothing. A gate is a singleton shared by every credential
/// domain and by all callers, so it must be safe for concurrent calls. A gate is asked about the text of a caller, so it sees what <see cref="ICommandPolicy"/> cannot: the commands that a caller sends on a session it holds
/// (<see cref="INetTillerClient.ExecuteAsync{T}"/>, <see cref="INetTillerDeviceClient.OpenAsync"/>), and so the commands and lines of the batch and configuration steps and activities of the product, with no change to either.
/// </para>
/// <para>
/// <b>What is asked.</b> Every entry of <see cref="DeviceSession"/> that hands text of the caller to the device: <see cref="DeviceSession.SendCommandAsync"/> (kind <see cref="WriteKind.Command"/>), the lines of
/// <see cref="DeviceSession.SendConfigAsync"/> (<see cref="WriteKind.ConfigLine"/>), the configuration-mode command the caller chose (<see cref="WriteKind.ConfigModeCommand"/>, for a send and for
/// <see cref="DeviceSession.EnterConfigModeAsync"/>), <see cref="DeviceSession.WriteAsync"/> (<see cref="WriteKind.Raw"/>), a configuration read with a command of the caller, and the device-changing steps the engine takes
/// for the caller: a commit (<see cref="WriteKind.Commit"/>, text = the comment, with the label, the replace flag, the confirm time and the partial scope in <see cref="GatedWrite.Commit"/> when the commit asks for them) and
/// the save of a send (<see cref="WriteKind.Save"/>). The gate is asked <b>before</b> anything is written for the entry and before the clock of the operation starts, so the time a gate takes is not part of the duration of the
/// command. The request of an upload is asked about too, by the client and not by a session (<see cref="WriteKind.FileTransfer"/>): once for the whole request, before the approval hooks are asked and before the client takes a lease
/// or opens a connection; a call that a filter runs again after a refusal is asked again. The text is the direction and the path of the file, one space between them, and never the local path or the content. The path is the file system joined to
/// the remote path (as the command set of the platform joins them) only when the plan of the transfer names a file system, which the request or its remote path does; a request that names none keeps the remote path as the caller gave it
/// (the default file system of Linux and a file system that the device reports after the connection is open do not count). The text is not canonicalised: <c>..</c> segments, repeated or <c>/./</c> separators and the letter case reach the
/// gate as given. That one question covers the staged move into place and the deletes that clean up the upload.
/// </para>
/// <para>
/// <b>What is not asked.</b> The text the engine writes by itself stays ungated: the login, the enable secret, the pager keys, the Enter that finds a prompt, the built-in command that enters configuration mode, the lines that
/// leave a mode, the probes of detection, the logout, the secrets, the default command of a configuration retrieval,
/// and the commands that a file transfer issues (the checks, the staging, the move and the deletes: they are the
/// engine's text, and the request that causes them is asked about as a whole). A download is not
/// asked about (a gate that denies everything must not break configuration retrieval or a download). The transport that is handed to a capability provider is host-trusted code and is not asked about. A session that was built by hand is governed only when its author sets
/// <see cref="DeviceConnectionOptions.WriteGate"/>. A gate judges text, and it is not authorization: a device accepts abbreviations and aliases a rule may not expect, and raw writes can be split below any text rule.
/// </para>
/// <para>
/// <b>What a gate does not see.</b> Three limits are by design, and a host that needs them closed closes them itself. (1) <b>The file channel.</b> The channel that carries the bytes of an upload (SCP, for example) is not a session, so a gate
/// judges the request of an upload by its remote path and never by what is uploaded, and the capability channels that a provider opens on the connection (an exec channel, a copy) carry text that no gate is asked about; a read-only mode of the
/// host that must also close those closes them itself. (2) <b>The options of a commit that are not in the detail.</b> The text of a
/// <see cref="WriteKind.Commit"/> is the comment, and <see cref="GatedWrite.Commit"/> holds the label, the replace flag, the confirm time and the parts of a partial commit; whatever else a platform adds to the commit line from its own
/// options (a check, a forced commit, the word that leaves configuration mode) is in neither, and the commit that a configuration send asks for with <see cref="ConfigOptions.CommitAfter"/> carries its comment alone, so a rule that
/// must judge those judges the request that holds them. (3) <b>Time.</b> The gate is asked, never timed: see the remark on a gate that does not answer.
/// </para>
/// <para>
/// <b>Several gates.</b> They are asked in registration order, all must allow, and the first denial wins and stops the chain.
/// </para>
/// <para>
/// <b>An approval.</b> A gate cannot ask anyone for an approval, and the approval hooks are asked before the session exists. When command policies asked for the approval of a call and every hook allowed it and confirmed the codes, the request a gate is given lists them
/// (<see cref="PolicyContext.ApprovedReasonCodes"/> on <see cref="WriteGateRequest.Operation"/>); the list is empty for the commands of a call that no policy judged, such as a caller-defined operation, and the operation is <see langword="null"/>
/// for a session that has no context. A gate that has a rule for writes that need approval allows a write only when the reason code of that write's rule is in the list, and refuses the others with a code of its own.
/// </para>
/// <para>
/// <b>Fail closed.</b> A gate that throws, or answers <see langword="null"/>, denies the write with the reason code <c>gate.failed</c>; what it threw is neither in the message nor chained, because it may quote the text.
/// The cancellation of the caller is never a denial: it reaches the caller as the <see cref="OperationCanceledException"/> it is. A denial reaches the caller as a <see cref="DeviceUnsupportedException"/> (failure kind
/// <see cref="NetTillerFailureKind.Unsupported"/>) whose message is fixed text with the reason code and nothing else: never the text. It leaves the session usable.
/// </para>
/// <para>
/// <b>Configuration sends.</b> The gate is asked about the whole list before the first line is written, so a line that is denied leaves the device untouched. It is asked about each line again as the line is written, as the last
/// guard; a denial there is reported after the session has left configuration mode and, where the send asked for it, discarded the candidate, and the lines before it stay written (<see cref="DeviceSession.ConfigLinesSent"/>).
/// </para>
/// <para>
/// A gate must be quick and must not block its calling thread: it holds the session, and so the device slot, while it decides. It receives texts that can hold a secret and must not log them. The wait for a gate ends at the
/// cancellation of the caller even when the gate does not observe its token (the gate is abandoned, and a failure it ends with later is read and dropped), but the engine sets no time bound unless the host asks for one
/// (<see cref="NetTillerOptions.GovernanceCallTimeout"/>, off by default): a gate that hangs while the caller never cancels holds the write, and with it the session, so a gate that calls another service bounds that call itself. With the
/// option set, a gate that has not answered at the bound is abandoned and denies with the reason code <c>governance.timeout</c>; the timer is armed immediately before the gate is called, so a gate that blocks its
/// calling thread cannot be abandoned while it blocks.
/// </para>
/// <para>
/// <b>Checking a gate.</b> The session write gate scenarios of <c>NetTiller.TestKit</c> (<c>SessionWriteGateContractScenarios</c>, run by deriving <c>SessionWriteGateContractTests</c> and supplying an <c>ISessionWriteGateContractHarness</c>) check the contract above for any
/// implementation: a gate that passes them keeps it.
/// </para>
/// </remarks>
/// <seealso cref="WriteGateRequest"/>
/// <seealso cref="DeviceConnectionOptions.WriteGate"/>
public interface ISessionWriteGate
{
	/// <summary>Decides whether the writes of a request may be made.</summary>
	/// <param name="request">The pending writes and the operation they belong to. The same instance goes to every gate of the chain.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision, with a reason code from the grammar of <see cref="CommandPolicyDecision"/>. A <see langword="null"/> decision is a denial.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken);
}
