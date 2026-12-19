// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Configures how NetTiller connects to network devices: target defaults, credentials, timeouts, concurrency protection, and output handling.
/// </summary>
/// <remarks>
/// <para>
/// Bound per credential domain: the unkeyed registration uses <c>IOptions&lt;NetTillerOptions&gt;</c>; a keyed
/// registration (<c>AddNetTiller(..., serviceKey)</c>) uses the named options whose name equals the service key.
/// Store <see cref="Password"/>, <see cref="PrivilegedModeSecret"/>, <see cref="PrivateKey"/> and <see cref="PrivateKeyPassphrase"/> in
/// application secrets or a secure configuration provider; never commit them to source control. A value of one of the four can also be a reference to a secret that a registered <see cref="ISecretDecoder"/> decodes (for
/// example <c>secret:vault:network/core</c>), so the options hold where the secret is and not the secret itself.
/// </para>
/// <para>
/// The options of a wire protocol belong to the package that serves it, not to this class: the host-key pins, the jump host and the keepalive of SSH are
/// <c>SshOptions</c> of the SSH package, and the opt-in for Telnet is <c>TelnetOptions.Allow</c> of the Telnet package. Each credential domain registers
/// its own (<c>UseSshProtocol</c> and <c>UseTelnetProtocol</c> on the builder returned by <c>AddNetTiller</c>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetTillerOptions
{
	/// <summary>The default value of <see cref="FileTransferTimeout"/>.</summary>
	internal static readonly TimeSpan DefaultFileTransferTimeout = TimeSpan.FromMinutes(30);

	/// <summary>The default value of <see cref="FileTransferStartTimeout"/>.</summary>
	internal static readonly TimeSpan DefaultFileTransferStartTimeout = TimeSpan.FromSeconds(30);

	/// <summary>The default value of <see cref="SessionCloseTimeout"/>.</summary>
	internal static readonly TimeSpan DefaultSessionCloseTimeout = TimeSpan.FromSeconds(10);

	/// <summary>The default value of <see cref="ApprovalTimeout"/>.</summary>
	internal static readonly TimeSpan DefaultApprovalTimeout = TimeSpan.FromSeconds(30);

	/// <summary>The default value of <see cref="MaxBufferedOutputLength"/>: 16 Mi (16,777,216) characters.</summary>
	internal const int DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH = 16 * 1024 * 1024;

	/// <summary>Gets the time limit of the cleanup that follows a failed upload: removing the partial or unverified file from the device.</summary>
	/// <value>Thirty seconds; a fixed, non-configurable limit.</value>
	/// <remarks>
	/// The cleanup has a limit of its own because the token of the transfer is already cancelled or expired when a copy fails that way. It runs
	/// after <see cref="FileTransferTimeout"/> has elapsed, so a caller that bounds a whole transfer from outside (for example a workflow step
	/// timeout) must allow this much on top of <see cref="FileTransferTimeout"/>, <see cref="ConnectionTimeout"/> and <see cref="SessionCloseTimeout"/>,
	/// or its own timeout would replace the report of the transfer's timeout.
	/// </remarks>
	public static TimeSpan FileTransferCleanupTimeout { get; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the default device host, used when a <see cref="DeviceTarget"/> supplies none.</summary>
	/// <value>A host name or IP address, or <see langword="null"/>.</value>
	public string? Host { get; set; }

	/// <summary>Gets or sets the default device port.</summary>
	/// <value>A TCP port, or <see langword="null"/> to use the default port of the session protocol of the credential domain.</value>
	/// <remarks>
	/// <para>
	/// The port of a call is, in this order: the <see cref="DeviceTarget.Port"/> of the target, this value, the default port of the session protocol of the credential domain (the <c>DefaultPort</c> of the options of the protocol,
	/// else the constant of the protocol, for example <c>SshOptions.DEFAULT_PORT</c> of the SSH package), and otherwise the call is refused with the statement that the protocol has no default port. The core holds no port number of its own:
	/// a protocol that declares no default port needs a port from the target or from this value. The value applies to the session protocol of the credential domain only.
	/// </para>
	/// <para>
	/// A layer above the client that needs the port a call will use asks the <see cref="IDeviceEndpointResolver"/> of the credential domain, which applies the same order.
	/// </para>
	/// </remarks>
	public int? Port { get; set; }

	/// <summary>Gets or sets the default device type key.</summary>
	/// <value>A device type such as <c>cisco_ios</c>, or <see langword="null"/>.</value>
	public string? DeviceType { get; set; }

	/// <summary>Gets or sets the Enter sequence of the devices of this credential domain.</summary>
	/// <value>One or two carriage returns or line feeds, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> (<see cref="EnterSequenceText"/>), or <see langword="null"/> (the default) to leave it to the driver.</value>
	/// <remarks>
	/// <para>
	/// The Enter sequence of a session is, from the highest: <see cref="DeviceConnectionOptions.EnterSequence"/>, <see cref="DeviceTarget.EnterSequence"/>, the entry of <see cref="EnterSequences"/> for the device type, this value, the sequence
	/// that was set for the driver (<see cref="DriversBuilderExtensions.UpdateEnterSequence"/>), and the one of the description of the platform. This value applies to every device of the domain whatever its type, so set it for a domain whose
	/// devices all need it, and use <see cref="EnterSequences"/> otherwise. The names make it possible to set the value from the environment or the command line, which cannot carry a control character.
	/// </para>
	/// </remarks>
	public string? EnterSequence { get; set; }

	/// <summary>Gets the Enter sequences of this credential domain by device type.</summary>
	/// <value>A map that compares the keys ignoring case; empty by default. A key is a device type of a call or the name of its platform, for example <c>mikrotik_routeros</c>; a value is read like <see cref="EnterSequence"/>.</value>
	/// <remarks>An entry for the device type of a call wins over <see cref="EnterSequence"/>. The map is bound from configuration (<c>EnterSequences:mikrotik_routeros = CR</c>).</remarks>
	public Dictionary<string, string> EnterSequences { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the account used to authenticate to devices.</summary>
	/// <value>A user name, or <see langword="null"/> if not yet configured.</value>
	public string? Username { get; set; }

	/// <summary>Gets or sets the account password (password and keyboard-interactive authentication).</summary>
	/// <value>A password, a reference of the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c> (see <see cref="ISecretDecoder"/>), or <see langword="null"/>.</value>
	public string? Password { get; set; }

	/// <summary>Gets or sets the enable (privileged mode) secret.</summary>
	/// <value>A secret, a secret reference (see <see cref="ISecretDecoder"/>), or <see langword="null"/>.</value>
	public string? PrivilegedModeSecret { get; set; }

	/// <summary>Gets or sets PEM-encoded private key text used for public key authentication.</summary>
	/// <value>PEM text, a secret reference (see <see cref="ISecretDecoder"/>), or <see langword="null"/>.</value>
	public string? PrivateKey { get; set; }

	/// <summary>Gets or sets the path to a private key file on the local filesystem.</summary>
	/// <value>A file path, or <see langword="null"/>.</value>
	public string? PrivateKeyPath { get; set; }

	/// <summary>Gets or sets the passphrase protecting the private key.</summary>
	/// <value>A passphrase, a secret reference (see <see cref="ISecretDecoder"/>), or <see langword="null"/>.</value>
	public string? PrivateKeyPassphrase { get; set; }

	/// <summary>Gets or sets the maximum time to establish the connection to the device, authentication included.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 30 seconds.</value>
	public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the default time to wait for command output.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 10 seconds.</value>
	public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets the default time to wait while sending configuration.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 15 seconds.</value>
	public TimeSpan ConfigReadTimeout { get; set; } = TimeSpan.FromSeconds(15);

	/// <summary>Gets or sets the most characters of device output a session buffers while it waits for the end of a read.</summary>
	/// <value>A positive number of characters. Defaults to 16,777,216 (16 Mi characters, which take 32 MiB of memory).</value>
	/// <remarks>
	/// <para>
	/// The limit bounds what one read collects before the prompt (or the expected pattern) shows up, and the output of a whole configuration send. A
	/// device that never ends its output (a command that streams forever, or a hostile device) would otherwise grow the buffer until the process runs
	/// out of memory. The SSH transport applies the same value to the text that arrived from the device while nobody was reading it. When the limit is
	/// exceeded the read fails with a <see cref="DeviceOutputLimitExceededException"/> (a <see cref="DeviceReadException"/>) whose message names the limit
	/// and never contains any of the output, and whose <see cref="DeviceOutputLimitExceededException.Limit"/> carries it. The device may still be sending,
	/// so the state of the shell is unknown afterwards and the session is closed without the graceful logout, as after any failed operation.
	/// </para>
	/// <para>
	/// The read loops count characters after line-feed normalization and removal of escape sequences (an insert-line escape sequence counts as the lines it
	/// expands to, and is refused before it is expanded when that would exceed the limit). Text that is collected during a pause is counted the same way.
	/// </para>
	/// <para>
	/// Raise it for a command whose output is legitimately huge (some <c>show tech-support</c> commands print more than 16 Mi characters), or set
	/// <see cref="CommandOptions.MaxBufferedOutputLength"/> for that one command (the reader is assumed to keep up; text that piles up unread beyond this
	/// option's value in the transport still fails). A limit on the size of a stored or returned output that a caller applies after the read does not lower
	/// what a session buffers.
	/// </para>
	/// </remarks>
	public int MaxBufferedOutputLength { get; set; } = DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH;

	/// <summary>Gets or sets the maximum concurrent sessions per device, as counted by the lease coordinator of the service provider (protects device VTY lines).</summary>
	/// <value>A positive integer. Defaults to <c>1</c>.</value>
	/// <remarks>
	/// <para>
	/// A device is identified by <see cref="DeviceTarget.DeviceKey"/> when the target sets one, else by the <c>host:port</c> it is addressed at (so lab nodes that all
	/// listen on <c>127.0.0.1</c> on different ports do not wait for each other). The first caller that reaches a device decides its capacity.
	/// </para>
	/// <para>
	/// The limit counts connections to the device. An operation that needs more than one connection (a file transfer on a platform that cannot multiplex
	/// channels over the shell connection) takes that many slots at once, for its whole duration, and waits for them within <see cref="SessionAcquireTimeout"/>.
	/// With a limit of one, which is the default, it runs with the one slot it can get and the device sees the second connection. The device must accept the
	/// connections of one operation at once (enough VTY lines).
	/// </para>
	/// </remarks>
	public int MaxConcurrentSessionsPerDevice { get; set; } = 1;

	/// <summary>Gets or sets how long to wait for a per-device session slot before failing with a busy error.</summary>
	/// <value>A <see cref="TimeSpan"/>: zero (do not wait), a positive value of at most <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/>. Defaults to 30 seconds.</value>
	public TimeSpan SessionAcquireTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the longest time NetTiller waits for the connection of a session to close before it abandons the close.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <c>int.MaxValue</c> milliseconds. Defaults to 10 seconds.</value>
	/// <remarks>
	/// <para>
	/// A transport that closes with blocking calls can wait forever when the device closes the channel at the moment the client closes it. Without a limit
	/// such a close would never return, and the per-device slot (<see cref="MaxConcurrentSessionsPerDevice"/>) would stay taken for the life of the process.
	/// The close therefore runs on the thread pool and is waited for at most this long. When the time elapses NetTiller abandons the close, logs one warning
	/// (device host, port, and device type only), counts it in the <c>nettiller.session.dispose.abandoned</c> instrument, releases the device slot, and
	/// returns normally: closing a session never throws.
	/// </para>
	/// <para>
	/// An abandoned close is a contained leak, not a cure. The blocked close keeps one thread-pool thread until the process ends. The rest of the connection is
	/// torn down from other threads, so the device normally sees the connection end; if a device still holds the session, it is released by the device's own
	/// idle or keepalive timeout, so keep a VTY idle timeout configured on the device. Raise the value for devices that are slow to log out; do not lower it
	/// below the time a healthy device needs to answer a logout. The same limit also bounds each call to a session transcript sink (<see cref="ISessionTranscriptSink"/>): a sink that
	/// does not answer within it has failed, and the session ends once with the transcript failure. It is separate from <see cref="ConnectionTimeout"/>, which limits connecting.
	/// </para>
	/// </remarks>
	public TimeSpan SessionCloseTimeout { get; set; } = DefaultSessionCloseTimeout;

	/// <summary>Gets or sets the longest time each approval hook has to answer before the operation is denied.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <c>int.MaxValue</c> milliseconds; never unbounded. Defaults to 30 seconds.</value>
	/// <remarks>
	/// <para>
	/// Applies to the approval hooks (<see cref="Governance.IApprovalHook"/>) when the client of this credential domain asks them, one hook after the other, each with the whole time. A hook that has not answered when it has passed,
	/// measured on the <see cref="TimeProvider"/> of the client, <b>denies</b> the operation (the reason code <c>approval.timeout</c>): an approval that cannot be had fails closed, which is why the time is always bounded. The token
	/// the hook receives is canceled at that moment, and a hook that ignores it is given up on all the same once it has returned its task. The time cannot interrupt a hook that blocks its calling thread before it returns the task (a blocking
	/// call, sync-over-async); the caller then waits for as long as the hook blocks, so a hook must return at once and do its I/O asynchronously. Raise it for a hook that waits for a human; the time of the caller (a workflow step timeout, say) must allow for it, and
	/// for as many hooks as there are. It is separate from <see cref="ConnectionTimeout"/> and <see cref="SessionCloseTimeout"/>, and is not used when no hook is registered.
	/// </para>
	/// </remarks>
	public TimeSpan ApprovalTimeout { get; set; } = DefaultApprovalTimeout;

	/// <summary>Gets or sets the longest time one call to a session write gate or to a connection guard may take before the call is refused.</summary>
	/// <value><see langword="null"/> for no bound, which is the default; otherwise a <see cref="TimeSpan"/> of at least one millisecond and at most <c>int.MaxValue</c> milliseconds.</value>
	/// <remarks>
	/// <para>
	/// Applies to every <see cref="Governance.ISessionWriteGate.EvaluateAsync"/> and <see cref="Governance.IConnectionGuard.EvaluateAsync"/> call that the client of this credential domain makes, each call with the whole time and measured on the
	/// <see cref="TimeProvider"/> of the client. Without a bound a gate or a guard that never answers holds the call, and with it the session, the device slot and the lease, until the caller cancels. With a bound, a call that has not
	/// answered when the time has passed is refused, failing closed, with the reason code <c>governance.timeout</c>: a write that a gate has not judged is not made, and an attempt that a guard has not judged is not connected. The refusal of a gate is
	/// audited as <see cref="Governance.AuditOutcome.Denied"/> with that code; the refusal of a guard is a <see cref="DeviceBusyException"/> like every other refusal by a guard, and is audited as <see cref="Governance.AuditOutcome.Failed"/>. One
	/// warning is logged (event 11020), and the call that was waiting is released like any refused call: its session is closed or kept as for a refusal, its slot of the operation is cleared and its lease is released. The call that hung is abandoned, not stopped: its late
	/// answer is ignored, and a failure it ends with later is read. The cancellation of the caller always wins and stays a cancellation.
	/// </para>
	/// <para>
	/// The timer is armed immediately before the gate or the guard is called, so a gate or a guard that blocks its calling thread (a blocking call, sync-over-async) and then returns a task that has not ended is refused once the time has passed, but one that
	/// blocks the thread past the time cannot be abandoned while it blocks, and the caller waits for as long as it does: a
	/// gate or a guard must return at once and do its I/O asynchronously. It does not bound
	/// <see cref="Governance.IConnectionGuard.ObserveAsync"/>, which has its own bound, <see cref="SessionCloseTimeout"/>,
	/// and it is not used when no gate and no guard is registered. A session that was built by hand and
	/// given a gate is not under it. Keep the value above the time a healthy gate or guard needs, including a gate that waits for a remote policy service.
	/// </para>
	/// </remarks>
	public TimeSpan? GovernanceCallTimeout { get; set; }

	/// <summary>Gets or sets what the client does when an audit sink cannot record an event.</summary>
	/// <value>A defined <see cref="Governance.AuditFailureMode"/>. Defaults to <see cref="Governance.AuditFailureMode.FailOpen"/>.</value>
	/// <remarks>
	/// <para>
	/// Applies to the audit sinks (<see cref="Governance.IAuditSink"/>) when the client of this credential domain writes an event; the sinks themselves are shared by every domain. With <see cref="Governance.AuditFailureMode.FailOpen"/>, the default, a sink that fails loses
	/// its event, the failure is logged (event 11000) and the operation goes on. With <see cref="Governance.AuditFailureMode.FailClosed"/> the client first writes an <see cref="Governance.AuditOutcome.Started"/> event and refuses the operation, before it opens
	/// or asks anything, when a sink cannot record it; the event that records how the operation ended stays best effort. Without an audit sink the mode would do nothing and every operation would run unaudited, so
	/// <see cref="Governance.AuditFailureMode.FailClosed"/> with no sink registered fails the validation of the options: a host that validates on start does not start, and any other host fails at the first use of the client.
	/// </para>
	/// </remarks>
	public Governance.AuditFailureMode AuditFailureMode { get; set; } = Governance.AuditFailureMode.FailOpen;

	/// <summary>Gets or sets the local directory that file transfers are confined to.</summary>
	/// <value>An absolute directory path, or <see langword="null"/> to disable local-path transfers.</value>
	public string? FileTransferRoot { get; set; }

	/// <summary>Gets or sets the overall time limit of one file transfer, including its verification.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <c>int.MaxValue</c> milliseconds. Defaults to 30 minutes.</value>
	/// <remarks>
	/// The limit covers the whole <see cref="INetTillerClient.TransferFileAsync"/> call after the connection exists: the checks on the
	/// device, the SCP copy, and the hash verification. It does not change the time that opening a connection (<see cref="ConnectionTimeout"/>)
	/// or closing one (<see cref="SessionCloseTimeout"/>) may take. When it elapses the transfer is cancelled, the connections are released, and
	/// the call fails with a <see cref="DeviceFileTransferException"/> (a caller's own cancellation
	/// surfaces as <see cref="OperationCanceledException"/> instead). The wait for the first answer of the device has a shorter limit of its own,
	/// <see cref="FileTransferStartTimeout"/>.
	/// </remarks>
	public TimeSpan FileTransferTimeout { get; set; } = DefaultFileTransferTimeout;

	/// <summary>Gets or sets the longest time a file transfer waits for the device to start answering on the file channel.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <c>int.MaxValue</c> milliseconds. Defaults to 30 seconds.</value>
	/// <remarks>
	/// <para>
	/// The time runs from the command that starts the transfer on the file channel (<c>scp</c>) to the first byte the device answers with. A device or an SSH server that refuses the command and keeps the
	/// channel open sends nothing, and the SSH library does not report the refusal, so without this limit the caller would wait for <see cref="FileTransferTimeout"/>. When the time elapses the transfer fails with
	/// a <see cref="DeviceFileTransferException"/> (a fixed sentence, no path and no device text), the file channel is closed, and the connections are released like after any other failed transfer.
	/// </para>
	/// <para>
	/// The default is the limit of opening a connection (<see cref="ConnectionTimeout"/>) and three times the <see cref="ReadTimeout"/> of a command. Starting a transfer asks the device to authorize and start
	/// the command and to open the file, which is more than echoing a command, and a device that is busy or has slow flash can take several seconds; raise the value for such devices, and lower it on a fast
	/// network to fail sooner. The limit applies to the first answer only: once the device has answered, the transfer is as slow as the device and the link are, within <see cref="FileTransferTimeout"/>. When
	/// both limits would end a transfer, the one that comes first applies, so a value above <see cref="FileTransferTimeout"/> has no effect.
	/// </para>
	/// </remarks>
	public TimeSpan FileTransferStartTimeout { get; set; } = DefaultFileTransferStartTimeout;

	/// <summary>Gets or sets whether the configuration text of a <see cref="ConfigSnapshot"/> has secret lines masked.</summary>
	/// <value><see langword="true"/> (default) to redact.</value>
	/// <remarks>
	/// <para>
	/// Read by <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/>, which returns a <see cref="ConfigSnapshot"/>
	/// whose <see cref="ConfigSnapshot.Text"/> is masked when this is <see langword="true"/>. The masking is the built-in redaction rules (<see cref="ConfigRedactor"/> describes them; no verb takes one out), what keeps the result safe whatever the rules say,
	/// the secret-line and stateful rules that were added to the container and <see cref="SecretLinePatterns"/>, all as
	/// they are when the client is made. This switch is read then too, so a later change has no effect.
	/// <see cref="ConfigRedactor.Redact(string, IEnumerable{string})"/> is the masking of a text that belongs to no
	/// container: the built-in rules and the patterns of the call, without the rules of a container.
	/// </para>
	/// <para>
	/// The hash of the snapshot is over the unredacted text either way. This option does not affect <see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/> (reached through
	/// <see cref="INetTillerClient.ExecuteAsync{T}"/>) or the outputs of commands, which <see cref="RedactCommandOutput"/> governs.
	/// </para>
	/// </remarks>
	public bool RedactConfigSecrets { get; set; } = true;

	/// <summary>Gets or sets whether the device text that the sessions of the client hand to their callers has its secrets masked.</summary>
	/// <value><see langword="false"/> (default): the output of commands is returned exactly as the device printed it. <see langword="true"/> masks it.</value>
	/// <remarks>
	/// <para>
	/// With <see langword="true"/>, the sessions that the client of this credential domain opens redact device text with the redaction of a configuration snapshot: the built-in rules, the secret-line and stateful rules that were added to the container
	/// and <see cref="SecretLinePatterns"/>, with the same handling of a line of more than 4096 characters, of a rule that
	/// times out and of terminal control characters. In this text, unlike in a snapshot, a line that holds a character or
	/// sequence that can move the cursor, or remove, overwrite or reorder text, is also masked whole, wherever it stood in
	/// what the device wrote: a tab, colours and the other graphic renditions, and the private modes of the cursor keys,
	/// cursor blinking, cursor visibility and bracketed paste, are not such a one. The value is read when the client is
	/// made, so a later change has no effect, and it is independent of
	/// <see cref="RedactConfigSecrets"/>, which governs the text of the snapshot of <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> only. The setting applies where the text leaves the engine: prompt detection,
	/// error patterns, <see cref="CommandOptions.FailedWhenContains"/>, pagination and every other decision of the engine are made on the text as the device printed it, and hashes are unchanged. What the products built from the client decide from the text that it returns
	/// (a guard of a configuration step, a port-state check) is decided on the redacted text.
	/// </para>
	/// <para>
	/// <b>Covered:</b> <see cref="CommandResult.Output"/>, <see cref="CommandResult.Prompt"/>, <see cref="CommandResult.Parsed"/> and <see cref="CommandResult.ParseError"/> (the parser reads the redacted text) of <see cref="INetTillerClient.SendCommandAsync"/>,
	/// <see cref="INetTillerClient.SendCommandsAsync"/> and of the commands sent on a session of <see cref="INetTillerClient.ExecuteAsync{T}"/> (a fleet run included) or of <see cref="INetTillerDeviceClient.OpenAsync"/>; <see cref="ConfigResult.Output"/>; the text that
	/// <see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/>,
	/// <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/>,
	/// <see cref="DeviceSession.EnterConfigModeAsync"/>, <see cref="DeviceSession.ExitConfigModeAsync"/>, a save and an
	/// operation that a driver built return; the
	/// <see cref="DeviceConfigException.Command"/>, <see cref="DeviceConfigException.MatchedError"/> (the whole lines that hold the match) and <see cref="DeviceConfigException.Output"/> of a refused send, commit or save; the partial output of a read that timed
	/// out; and <see cref="DeviceProbeResult.Prompt"/>. The step and activity results of the products that are built from these carry the redacted text. A redaction that fails (a rule that throws, a text that never settles) masks every line of the text and does not throw.
	/// </para>
	/// <para>
	/// <b>Replies that are not whole.</b> A read that ends where the device had not printed its prompt (<see cref="CommandOptions.ReplyEndPattern"/>, <see cref="CommandOptions.ReadUntilQuiet"/>, a timeout) can stop inside a line or a block: a last line that had not ended is masked, and so is the whole of the
	/// next reply of the session, because the rest can be anywhere in it. The reply after a failed operation or a raw write
	/// (<see cref="DeviceSession.WriteAsync"/>) is masked whole for the same reason, and the session pool does not reuse a
	/// session in that state. A line that a carriage return that ends no line splits is masked, every part of it, whether
	/// or not a rule finds anything in it, and so is every part of a line with a character or sequence that can rewrite it;
	/// a line elsewhere in the same text that reads like a piece of one of these, white space, control characters and
	/// sequences aside, is masked too. A return before which the line showed nothing but spaces, tabs, graphic renditions
	/// and those private modes splits nothing, so what follows it is redacted by the rules alone.
	/// </para>
	/// <para>
	/// <b>Refused while on,</b> because what would result cannot be redacted: <see cref="DeviceSession.ReadAsync"/>; the
	/// facilities of a leased session (<see cref="DeviceSessionLease.GetCapabilityAsync{T}"/>), whose own channels would
	/// hand out raw text; an operation of a driver whose result is not text; a configuration line that holds
	/// <see cref="ConfigRedactor.MASK"/>, which is a redacted copy that would write the mask to the device; and more sent lines that hold a secret than a session can remember. The operation runner refuses an endpoint
	/// whose protocol does not set <c>PayloadRedaction</c> on its descriptor.
	/// </para>
	/// <para>
	/// <b>Never beside a recording,</b> which receives the text as the device printed it. The options are refused with
	/// <see cref="SessionLogDirectory"/> set; a client is refused when a transcript sink reaches it
	/// (<see cref="TelemetryBuilderExtensions.AddTranscriptSink{T}"/>, a sink registered in the container,
	/// the file sink); a session is refused that has a <see cref="DeviceConnectionOptions.TranscriptWriter"/> or
	/// <see cref="DeviceConnectionOptions.TranscriptSink"/>, also one that a session factory of the host added (that
	/// session has then logged in already, so its greeting and login are in the recording); and the recording
	/// decorator of the testing package refuses its connections. The refusals carry a fixed message that names both settings.
	/// </para>
	/// <para>
	/// <b>What the rules can see:</b> they are line rules for the syntax of configurations. A line that the session sent and that the rules mask is masked too where a reply ends a line with it, which covers the echo behind a prompt; an echo that the device
	/// wraps or rewrites, a secret that a device quotes on its own (in an error text, a log or a command history) and a secret in a form that no rule knows are not found.
	/// </para>
	/// <para>
	/// <b>Not covered:</b> a transport, a transport factory or a session factory of the host that records or hands out text on its own; raw access to the transport by a capability provider; the contents of a file that a transfer downloads;
	/// the snapshot text of a domain with <see cref="RedactConfigSecrets"/> off; a session that was not opened by the
	/// client (<see cref="DeviceSession.CreateAsync"/>, or the session factory used directly); the failure of a login of a
	/// session factory that makes options of its own; <see cref="DeviceProbeResult.ServerVersion"/>; and the text that the
	/// caller passed in (<see cref="CommandResult.Command"/>, <see cref="CommandResult.PlannedText"/>,
	/// <see cref="CommandResult.FailureMatch"/>, <see cref="ConfigResult.PlannedLines"/>). A host that masks text for
	/// display with the static <see cref="ConfigRedactor"/> does not apply the rules that were added to the container.
	/// </para>
	/// </remarks>
	public bool RedactCommandOutput { get; set; }

	/// <summary>Gets the additional regular expressions whose matching configuration lines are redacted.</summary>
	/// <value>A list of patterns; never <see langword="null"/>.</value>
	/// <remarks>
	/// <para>
	/// Applied together with the built-in rules when <see cref="RedactConfigSecrets"/> is <see langword="true"/>, and to command output when <see cref="RedactCommandOutput"/> is; see <see cref="ConfigRedactor"/> for the
	/// syntax: a pattern with a named group <c>secret</c> masks only that group, otherwise the whole line is masked. A
	/// pattern that is not a valid regular expression fails the validation of the options. The list is read when the client
	/// is made and copied then: a change that is made afterwards has no effect.
	/// </para>
	/// <para>
	/// A plugin that knows a secret line of its platform adds a rule of its own with <see cref="ConfigBuilderExtensions.AddSecretLineRule"/>; the client applies the rules of its plugins after these patterns, to every credential domain, so the two lists add up and neither replaces the other.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append patterns.")]
	public List<string> SecretLinePatterns { get; } = [];

	/// <summary>Gets or sets a directory to which session transcripts are written (secrets masked). Off when <see langword="null"/>.</summary>
	/// <value>An absolute directory path, or <see langword="null"/> (the default) for no transcripts. A blank value is refused when the options are validated.</value>
	/// <remarks>
	/// <para>
	/// The client writes one newline-delimited JSON file per session, named <c>{start}-{sessionId}-{n}.ndjson</c> (start in UTC as <c>yyyyMMddTHHmmssZ</c>, the session id without dashes, <c>n</c> the number of the
	/// file), created when the first entry arrives and readable by its owner only on Unix. The name holds no host, device name or user. The file holds a header line and one event per line: what the device sent, the
	/// writes of the final logout (the commands the client sends are not recorded; a caller that opens a <see cref="DeviceSession"/> itself can record them with <see cref="DeviceConnectionOptions.TranscriptRecordsWrites"/>),
	/// the failure of an operation, and the close. Every credential of the session is masked in everything written, also
	/// when a secret arrives in pieces. A file is at most 4 MiB and a session writes at most four files; the transcript
	/// then ends with a marker. See <see cref="SessionTranscriptFileOptions"/>.
	/// </para>
	/// <para>
	/// A transcript is a record, so a session does not go on without it: when the directory cannot be created or a file cannot be written or closed, the session fails with a <see cref="NetTillerException"/> whose
	/// message is fixed text (never device text or a secret), and one Warning is logged. The directory is not cleaned up: rotate and expire the files with the tools of the host.
	/// </para>
	/// <para>
	/// The exception is a credential domain that also has a sink of a plugin (<see cref="TelemetryBuilderExtensions.AddTranscriptSink{T}"/>): the directory is then one of several sinks that each get the transcript, a directory that
	/// cannot be created or written is left out for the rest of the session, one Warning (event 9100) names the step and the type of the exception, and the session goes on as long as another sink remains. The record in the directory
	/// is then best effort, and the Warning is the only report of a lost file.
	/// </para>
	/// <para>
	/// The files are written by the file transcript sink, a default group of NetTiller.Core that <c>AddNetTiller</c> puts in force for each credential domain (<see cref="TelemetryBuilderExtensions.AddFileTranscriptSink"/>). Removing the sink for a
	/// domain whose options name a directory (<see cref="TelemetryBuilderExtensions.RemoveFileTranscriptSink"/>, <c>RemoveDefaults</c>) is a problem of the validation of the options of that domain, because no sink would write the directory.
	/// </para>
	/// <para>
	/// A directory cannot be combined with <see cref="RedactCommandOutput"/>: the files hold the text as the device printed it, so the validation of the options refuses the two together.
	/// </para>
	/// </remarks>
	public string? SessionLogDirectory { get; set; }

	/// <summary>Gets or sets whether sessions are kept open between calls.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// <b>Off.</b> A call opens a session, runs, and closes it. Nothing else runs: no pool object exists, no timer, no extra state. This is the default and the only mode that never shares the state of a shell.
	/// </para>
	/// <para>
	/// <b>On.</b> A call that sends commands or configuration returns its session to the pool when it ends well, and the next call for the same device with the same credentials takes it instead of connecting. A session
	/// goes back only when it is ready, its shell state is known, it is at a prompt of the user or privileged mode (not in a configuration mode, not in a candidate), it wrote no configuration lines that still wait for a commit, and it is younger than
	/// <see cref="SessionPoolMaxLifetime"/>. Every reuse starts with a health check: Enter, and a prompt within one second. A session that fails it is closed and the call connects anew.
	/// </para>
	/// <para>
	/// <b>What a pool shares.</b> The shell, and so what a command left behind in it: the current directory and the variables of a Linux shell, a terminal setting, the privileged mode. Two callers with the same
	/// credentials share it. Use the pool for devices whose connect is slow (some platforms need several seconds per session) and whose commands leave nothing behind.
	/// </para>
	/// <para>
	/// <b>Device slots.</b> A pooled session keeps the device slot it was opened with (see <see cref="MaxConcurrentSessionsPerDevice"/>), so an idle session counts against the limit. A pooled call that has to connect closes the idle sessions its client holds for the device, and any call
	/// that is refused a slot closes the idle connections of the device in every pool of the container. A session is not pooled while another call asks for a slot of its device, nor after its lease is lost. Idle sessions are closed after
	/// <see cref="SessionPoolIdleTimeout"/> by a sweep that closes at most a bounded number of sessions at a time, and every pooled session is closed with the usual close bound
	/// (<see cref="SessionCloseTimeout"/>) when the client is disposed.
	/// </para>
	/// </remarks>
	public bool SessionPoolEnabled { get; set; }

	/// <summary>Gets or sets the most idle sessions the pool keeps.</summary>
	/// <value>From 1 to 256; 8 by default. When the pool is full the session that has been idle longest is closed to make room. It has no effect while <see cref="SessionPoolEnabled"/> is <see langword="false"/>.</value>
	public int SessionPoolMaxIdleSessions { get; set; } = 8;

	/// <summary>Gets or sets how long a session may stay idle in the pool.</summary>
	/// <value>From one second to 24 hours; one minute by default. Keep it below the idle timeout of the VTY lines of the devices.</value>
	public TimeSpan SessionPoolIdleTimeout { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets how long a pooled session may live, counted from the connect, however often it is reused.</summary>
	/// <value>From one second to 24 hours and at least <see cref="SessionPoolIdleTimeout"/>; 15 minutes by default.</value>
	public TimeSpan SessionPoolMaxLifetime { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Builds the settings of the session pool that the client runs.</summary>
	/// <returns>The settings; they hold what the validator checks.</returns>
	internal SessionPoolOptions ToSessionPoolOptions() => new()
	{
		Enabled = SessionPoolEnabled,
		MaxIdleSessions = SessionPoolMaxIdleSessions,
		IdleTimeout = SessionPoolIdleTimeout,
		MaxLifetime = SessionPoolMaxLifetime,
	};
}
