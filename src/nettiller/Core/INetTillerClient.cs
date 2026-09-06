// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// One-shot façade for running operations against network devices; each call connects, runs, and disconnects.
/// </summary>
/// <remarks>
/// <para>
/// Thread-safe and registered as a singleton. A request that can never succeed (a target that is missing or has an unsupported device type, a command that is not one line of printable text, an option that cannot work) is refused before anything is opened,
/// and the refusal is thrown by the call itself, before a task is returned, by every operation; a failure that happens once the work has started is delivered in the task. The calls that reach a device run through the operation filters
/// (<see cref="INetTillerOperationFilter"/>), and every connection takes a lease on the device first, so the sessions to one device are limited
/// (<see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/>, <see cref="IDeviceLeaseCoordinator"/>). Use <see cref="ExecuteAsync{T}"/> for multi-step
/// flows that must share one connection.
/// </para>
/// </remarks>
public interface INetTillerClient
{
	/// <summary>Sends one command and returns its output.</summary>
	/// <param name="target">The device.</param>
	/// <param name="command">The command line.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The command result.</returns>
	Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Sends several commands over one connection.</summary>
	/// <param name="target">The device.</param>
	/// <param name="commands">The command lines, in order.</param>
	/// <param name="options">Optional command options applied to every command.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>One result per command, in order; when <see cref="CommandOptions.StopOnFailed"/> ended the batch at a failed result, the results up to and including that one.</returns>
	/// <remarks>Once an earlier command of the batch was sent, no failure of the batch is retriable, one that came before
	/// the write of a later command included: repeating the batch would run the earlier commands again. A batch declared as
	/// reading (<see cref="CommandOptions.Intent"/>) is the exception: its failures keep the retriability of their type. A
	/// command that the session write gate refuses ends the batch with a <see cref="DeviceUnsupportedException"/>, which
	/// reports <see cref="DeviceStateImpact.Unknown"/> when earlier commands of the batch ran, and
	/// <see cref="DeviceStateImpact.None"/> for the first command and for a dry run.</remarks>
	Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Sends configuration commands (enter config mode, send, exit) and optionally saves or commits.</summary>
	/// <param name="target">The device.</param>
	/// <param name="commands">The configuration lines, one line of printable text per element.</param>
	/// <param name="options">Optional configuration options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The configuration result.</returns>
	/// <remarks>
	/// <para>
	/// The request is checked before credentials are resolved and before anything is opened, so a refused request costs no connection: malformed lines, a
	/// request that would not persist, a save that the device type cannot do, and a commit comment that it cannot carry. A failure after the first line was
	/// written can leave the change partly applied; only a caller that knows the device state may send inverse lines. On Junos and PAN-OS a failed send that commits
	/// discards its lines itself, unless the candidate already held changes (<see cref="ConfigOptions.AutomaticRollback"/>).
	/// </para>
	/// <para>
	/// Failures, by exception type. <see cref="ArgumentException"/>: before connecting, when a line is <see langword="null"/> or is not a single line of printable
	/// text (it contains a line break inside the line, a NUL, or another control character other than a tab; a trailing line break is allowed), and when
	/// <see cref="ConfigOptions.ConfigModeCommand"/> is not one; every line is inspected before the first is sent, the message names the number of the line and never
	/// quotes it, and a multi-line banner is one element per line; after the lines were written (they are on the device, not committed), when a driver of the host's own refuses the commit of <see cref="ConfigOptions.CommitAfter"/> that it was about
	/// to write. <see cref="DeviceConfigException"/>: before connecting, when the device type applies configuration
	/// only on commit and the request would lose the change or leave it pending (see <see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/>), and after connecting,
	/// when the device rejects a line (<see cref="ConfigOptions.ErrorPattern"/> matched; the lines before a rejected one are already on the device), or refuses the commit, or the save of a send without a commit, after the lines.
	/// <see cref="DeviceUnsupportedException"/>: before connecting, for <see cref="ConfigOptions.CommitAfter"/> on a device type without a commit model (the
	/// message is the one the session gives for the same request, but no connection or login is made first), for a commit-only call (no lines, <see cref="ConfigOptions.CommitAfter"/>) on a device type whose
	/// uncommitted configuration is session-scoped, for <see cref="ConfigOptions.SaveAfter"/> on a device type without a save command (IOS-XR, Junos, PAN-OS,
	/// <c>linux</c>, <c>fortinet</c>, <c>generic</c>), and for a <see cref="ConfigOptions.CommitComment"/> that the device type cannot carry; after connecting, when
	/// <see cref="ConfigOptions.DiscardCandidateOnError"/> finds uncommitted changes in the candidate (no line is written) or a write gate refuses (a line that is refused as it is about to be written leaves the lines before it on the device).
	/// <see cref="DeviceOutputLimitExceededException"/>: when the output of the lines grew beyond
	/// <see cref="NetTillerOptions.MaxBufferedOutputLength"/>; the change may be partly applied. <see cref="DeviceCommitOutcomeUnknownException"/>: when a requested
	/// commit was sent and the device stopped answering, or a pattern that reads or judges its reply ran out of match time (the change may or may not be applied), or when the commit completed and a later step of the call failed
	/// (<see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>; the change is on the device); verify the device before retrying or rolling back.
	/// </para>
	/// </remarks>
	Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the device configuration as a snapshot that is safe to display or store, with a hash for drift detection.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">Which configuration to read.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The snapshot: the text (redacted when <see cref="NetTillerOptions.RedactConfigSecrets"/> is on, which is the default), its hash, and where it came from.</returns>
	/// <remarks>
	/// <para>
	/// The text of the returned <see cref="ConfigSnapshot"/> is redacted with the built-in redaction rules
	/// (<see cref="ConfigRedactor"/> describes them), the secret-line and stateful rules that were added to the container
	/// and <see cref="NetTillerOptions.SecretLinePatterns"/> of the credential domain that this client serves, as they were
	/// when the client was made.
	/// <see cref="ConfigSnapshot.Sha256"/> is the hash of the normalized <em>unredacted</em> text, so it does not change with the redaction setting.
	/// </para>
	/// <para>
	/// Only that snapshot text is redacted by <see cref="NetTillerOptions.RedactConfigSecrets"/>. Command output is not redacted by default: what <see cref="SendCommandAsync"/> returns for <c>show running-config</c>, and what
	/// <see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/> returns inside <see cref="ExecuteAsync{T}"/>, is exactly what the device printed,
	/// secrets included, unless <see cref="NetTillerOptions.RedactCommandOutput"/> is on. Treat unredacted output as a secret (a restorable backup may need it), and never log it or return it to untrusted callers.
	/// </para>
	/// <para>
	/// Failures, by exception type. <see cref="DeviceUnsupportedException"/>: before connecting, when the device type's driver has no command that displays
	/// <paramref name="source"/> (for example <c>linux</c> and <c>generic</c>); use the overload with <see cref="ConfigRetrievalOptions"/> to name the command.
	/// <see cref="DeviceConfigException"/>: when the device returned no text, or a reply that reads as a rejection of the command (a login that stayed in user mode
	/// because no enable secret is set, a command that the device or its authorization server denies). No snapshot is made of an error message; the exception
	/// carries no device output.
	/// </para>
	/// </remarks>
	Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default);

	/// <summary>Reads the device configuration with a command and read limit of the caller's choosing, as a snapshot.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">Which configuration to read. It selects the driver's command when <see cref="ConfigRetrievalOptions.Command"/> is not set, and labels the snapshot otherwise.</param>
	/// <param name="options">The retrieval options; validated when they were created.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The snapshot, exactly as for the overload without options.</returns>
	/// <remarks>
	/// <para>
	/// This is how a platform without a configuration command (<c>linux</c>, <c>generic</c>) is read: name the command in
	/// <see cref="ConfigRetrievalOptions.Command"/>. The command runs as an ordinary command (paging is already disabled by the session), so it can
	/// also read a part of the configuration. Only the text of the snapshot is redacted; see the overload without options.
	/// </para>
	/// <para>
	/// A caller that stores the hashes where they can be read by others asks for the keyed hash (<see cref="ConfigRetrievalOptions.KeyedHash"/>): the hash is then the HMAC-SHA256 of the
	/// text under the key of the caller, and <see cref="ConfigSnapshot.IsKeyedHash"/> says so.
	/// </para>
	/// <para>
	/// Failures, by exception type. <see cref="ArgumentNullException"/>: when <paramref name="target"/> or <paramref name="options"/> is <see langword="null"/>.
	/// <see cref="ArgumentException"/>: before connecting, when the keyed hash is on without a usable key, or a key is given without it.
	/// <see cref="DeviceUnsupportedException"/>: before connecting, when <paramref name="options"/> names no command and the driver has none for
	/// <paramref name="source"/>. <see cref="DeviceConfigException"/>: when the device returned no text, or a reply that reads as a rejection of the command; see the
	/// overload without options.
	/// </para>
	/// </remarks>
	Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default);

	/// <summary>Probes connectivity, authentication, and the device prompt without running a command.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A result describing whether the probe succeeded; transport failures are reported in the result, not thrown.</returns>
	/// <remarks>
	/// A lease store that cannot be reached is not a transport failure: the device is not contacted, and nothing is known about it. The probe asks its lease coordinator for a lease that continues under the limit of the local
	/// process in that case (<see cref="DeviceLeaseFailurePolicy.FailOpen"/>), so an outage of the store does not fail it. A coordinator that refuses the lease anyway fails the probe with a <see cref="DeviceLeaseStoreException"/>,
	/// which is thrown and not reported in the result.
	/// </remarks>
	Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Transfers a file to or from the device over SCP.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">The transfer request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The transfer result.</returns>
	/// <remarks>
	/// The file channel is an SCP exec channel on a connection that verifies the host key exactly like the interactive
	/// connection and honors a configured jump host. Local paths are confined to <see cref="NetTillerOptions.FileTransferRoot"/>
	/// and the whole transfer is bounded by <see cref="NetTillerOptions.FileTransferTimeout"/>; a device that does not start answering the copy within
	/// <see cref="NetTillerOptions.FileTransferStartTimeout"/> fails it sooner. A platform that accepts further channels on the connection of its shell
	/// (<see cref="PlatformDescriptor.SupportsMultipleChannels"/>, as <c>linux</c> does) carries the file channel on that connection, so the transfer holds one
	/// <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> slot. A platform that does not (<c>cisco_ios</c>, <c>cisco_xe</c>, <c>cisco_ioswlc</c>) gets a second connection without a shell and the transfer holds
	/// two slots, together or not at all, when the limit is two or more (with a limit of one it runs on the one slot and the device sees two connections). A malformed request (see
	/// <see cref="FileTransferRequest"/>) throws <see cref="ArgumentException"/> before any connection is opened. An upload is asked of the session write gate (<see cref="ISessionWriteGate"/>) once, before any approval hook is asked and before a slot is taken or a
	/// connection is opened; a refusal throws a <see cref="DeviceUnsupportedException"/>, and nothing is opened or changed on the device. A download is not asked about.
	/// </remarks>
	Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default);

	/// <summary>Runs an arbitrary multi-step operation over a single connection.</summary>
	/// <typeparam name="T">The operation result type.</typeparam>
	/// <param name="target">The device.</param>
	/// <param name="operation">The operation; it must not use the session concurrently.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The operation result.</returns>
	/// <remarks>
	/// <para>
	/// An exception that leaves <paramref name="operation"/> is reported to the session (<see cref="DeviceSession.NoteOperationFailure"/>), which then closes
	/// without the graceful logout unless the engine declared the failure harmless. An operation that catches an interrupted step and <em>returns</em> a result
	/// instead (a rollback that hit its deadline) must call <see cref="DeviceSession.NoteOperationFailure"/> itself, or the client sees a normal completion and
	/// waits for a logout that a command that is still running does not answer. <see cref="DeviceSession.ConfigLinesSent"/> tells whether a failed
	/// <see cref="DeviceSession.SendConfigAsync"/> wrote any line; a rejected line counts, so the count alone does not say that inverse lines
	/// are safe to send (see its remarks).
	/// </para>
	/// <para>
	/// A <see cref="NetTillerException"/> that leaves the operation after it sent a command, a configuration line or anything else that may change the device is marked as not retriable, with an impact other than
	/// <see cref="DeviceStateImpact.None"/>: the operation is the caller's own, so the client cannot know what it did.
	/// </para>
	/// </remarks>
	Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default);

	/// <summary>Detects a device's device type by probing it, without assuming one.</summary>
	/// <param name="target">
	/// The device. <see cref="DeviceTarget.DeviceType"/>, if set to a registered device type, is only a hint: detection connects without an assumed prompt, sends the session setup of that
	/// platform first and tries its probes first, and still judges every platform. A device type that is not registered is ignored.
	/// </param>
	/// <param name="options">Detection tuning, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The ranked candidates, the best guess, and its accuracy (0 when nothing matched).</returns>
	/// <remarks>
	/// <para>
	/// This is a default interface method, so an implementer of <see cref="INetTillerClient"/> that does not detect device types compiles without it. The default does not detect anything: it has no detector and no registry
	/// of its own to run one on, and it must not reach for the built-in ones, because the drivers of a host are not the built-in drivers. It returns a task that is faulted with a <see cref="NotSupportedException"/>. The client of <c>AddNetTiller</c>
	/// overrides it to use the <see cref="IDeviceTypeDetector"/> of its credential domain (<see cref="DetectorBuilderExtensions.UseDeviceTypeDetector{T}"/>) and the registry of the container.
	/// </para>
	/// <para>
	/// The result names platforms of the registry, so each name can be used to connect. Detection sends read-only commands only, is bounded in time and output
	/// (<see cref="DeviceTypeDetectionOptions"/>), and never throws for a device that does not answer: a device that matches nothing gives an empty result.
	/// </para>
	/// </remarks>
	Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, DeviceTypeDetectionOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		return Task.FromException<DeviceTypeDetectionResult>(new NotSupportedException("This client does not support device type detection. Use the client that AddNetTiller registers, or implement DetectDeviceTypeAsync."));
	}
}
