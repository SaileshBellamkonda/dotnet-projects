// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Defines the stable error codes that NetTiller activities embed in the reason of the failures they raise.
/// </summary>
/// <remarks>
/// <para>
/// An activity failure's reason starts with <c>[NT:&lt;Code&gt;]</c>, for example
/// <c>[NT:AuthFailed] Authentication to the device was rejected.</c>. The code carries no device output and is what
/// orchestrations branch on; use <see cref="NetTillerFailure.TryGetCode"/> to read it and
/// <see cref="NetTillerFailure.IsNonRetriable"/> to plug into a retry policy.
/// </para>
/// <para>
/// Non-retriable: <see cref="AUTH_FAILED"/>, <see cref="HOST_KEY_REJECTED"/>, <see cref="UNSUPPORTED"/>,
/// <see cref="CONFIG_REJECTED"/>, <see cref="COMMAND_REJECTED"/>, <see cref="TEMPLATE_NOT_FOUND"/>,
/// <see cref="COMMIT_OUTCOME_UNKNOWN"/>, <see cref="OUTPUT_LIMIT_EXCEEDED"/>, <see cref="PATTERN_TIMEOUT"/>, <see cref="READ_INCOMPLETE"/>, <see cref="TIMEOUT_AFTER_CHANGE"/>, <see cref="CONNECTION_LOST_AFTER_CHANGE"/>,
/// <see cref="PROMPT_LOST_AFTER_CHANGE"/>, <see cref="PARSE_FAILED_AFTER_CHANGE"/>, <see cref="UNKNOWN_AFTER_CHANGE"/>. Retriable:
/// <see cref="CONNECT_FAILED"/>, <see cref="TIMEOUT"/>, <see cref="DEVICE_BUSY"/>, <see cref="TRANSFER_FAILED"/>, <see cref="READ_FAILED"/>.
/// The remaining codes are neither: they are not classified as non-retriable, so a retry policy applies to them.
/// </para>
/// <para>
/// The constant names follow the repository's <c>UPPER_SNAKE</c> convention; the values are the PascalCase strings that
/// appear in failure reasons. New codes may be added in later versions, so callers must tolerate unknown values.
/// </para>
/// </remarks>
/// <seealso cref="NetTillerFailure"/>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention (see DTFxCoreConstants).")]
public static class DeviceErrorCodes
{
	/// <summary>Authentication to the device (or its privileged mode) was rejected.</summary>
	public const string AUTH_FAILED = "AuthFailed";

	/// <summary>The connection to the device could not be established.</summary>
	public const string CONNECT_FAILED = "ConnectFailed";

	/// <summary>The device's host key was not trusted.</summary>
	public const string HOST_KEY_REJECTED = "HostKeyRejected";

	/// <summary>The operation exceeded a connection, read, or activity timeout.</summary>
	public const string TIMEOUT = "Timeout";

	/// <summary>The device prompt was not found where it was expected.</summary>
	public const string PROMPT_NOT_FOUND = "PromptNotFound";

	/// <summary>The device rejected configuration input.</summary>
	public const string CONFIG_REJECTED = "ConfigRejected";

	/// <summary>The device rejected a command, as detected by the request's error pattern.</summary>
	public const string COMMAND_REJECTED = "CommandRejected";

	/// <summary>The device has no free session available (concurrency limit reached).</summary>
	public const string DEVICE_BUSY = "DeviceBusy";

	/// <summary>The request cannot be satisfied by the worker's configuration or the device type.</summary>
	public const string UNSUPPORTED = "Unsupported";

	/// <summary>No parse template exists for the device type and command.</summary>
	public const string TEMPLATE_NOT_FOUND = "TemplateNotFound";

	/// <summary>Output was parsed with a template that did not match it.</summary>
	/// <remarks>
	/// The command was sent before its output was parsed. A command activity reports this code only for a command declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>), so a retry policy runs it again; for any other command the same failure is
	/// <see cref="PARSE_FAILED_AFTER_CHANGE"/>.
	/// </remarks>
	public const string PARSE_FAILED = "ParseFailed";

	/// <summary>A file transfer failed.</summary>
	public const string TRANSFER_FAILED = "TransferFailed";

	/// <summary>A verification (guard precondition or transfer hash check) did not hold.</summary>
	public const string VERIFY_FAILED = "VerifyFailed";

	/// <summary>The failure could not be classified.</summary>
	/// <remarks>
	/// For a command that is not declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>), a command activity reports <see cref="UNKNOWN_AFTER_CHANGE"/> instead, unless the library says that the failure can be repeated or left the device untouched.
	/// </remarks>
	public const string UNKNOWN = "Unknown";

	/// <summary>A commit was sent to the device, but the device did not report its outcome, so the change may or may not have been applied.</summary>
	/// <remarks>
	/// Never retry blindly: a repeated commit can apply the change twice, re-arm the rollback timer of a confirmed commit, or start a
	/// second commit job. Verify the device state first (for example read the configuration again and compare its hash), then decide
	/// whether to send the change again. The raising operations are Config/Send with a commit and Config/Commit; a commit that
	/// was never sent (a timeout while connecting, in the guard's check, or while the lines of a push are still being written: the commit follows the
	/// last line) is <see cref="TIMEOUT"/> (a read timeout before the first line, or the activity's own time limit), which can be retried when no line was accepted, or <see cref="TIMEOUT_AFTER_CHANGE"/> (a read that timed out once lines were sent), which is not.
	/// When lines were accepted the failure is flagged as partially
	/// applied (<c>[NT:Partial=Yes]</c>), so read the device before retrying.
	/// The same code is used when the commit completed and a later step of the same call (leaving configuration mode, saving) failed;
	/// the change is then on the device, and the failure reason says that the commit completed but a later step failed. Both are
	/// reconciled the same way: by reading the device back.
	/// </remarks>
	public const string COMMIT_OUTCOME_UNKNOWN = "CommitOutcomeUnknown";

	/// <summary>The device sent more output than the worker's buffer limit allows, so the read was stopped.</summary>
	/// <remarks>
	/// A deterministic answer to the request: the same command produces the same flood on a retry, and every attempt can buffer up to the limit
	/// again, so it is never retried. Narrow the command (a filter, a more specific <c>show</c>) or raise the limit
	/// (<c>NetTillerOptions.MaxBufferedOutputLength</c>). The message never contains device output. When a commit was already sent, the failure is
	/// <see cref="COMMIT_OUTCOME_UNKNOWN"/> instead, because that is what decides how the caller must proceed.
	/// </remarks>
	public const string OUTPUT_LIMIT_EXCEEDED = "OutputLimitExceeded";

	/// <summary>A read from the device failed for a reason other than a timeout or the output limit: the device closed the channel, or a pattern of the driver could not be evaluated.</summary>
	/// <remarks>
	/// A read that ends this way can end in the middle of a command, so the device may have run what was sent; the failure data of a result says what the library knows about the effect on the device. A repeat
	/// can succeed, so this code is not final. A read that exceeded its time is <see cref="TIMEOUT"/> (or <see cref="TIMEOUT_AFTER_CHANGE"/>), one that exceeded the buffer limit is <see cref="OUTPUT_LIMIT_EXCEEDED"/>, and a pattern that ran out of match time in a failure that the
	/// library reports as not retriable is <see cref="PATTERN_TIMEOUT"/>. Any other read failure that the library reports as not retriable is <see cref="READ_INCOMPLETE"/>.
	/// </remarks>
	public const string READ_FAILED = "ReadFailed";

	/// <summary>The store that holds the device leases (the sessions limit shared between processes) could not be reached, so no lease was granted and the device was not contacted.</summary>
	/// <remarks>
	/// A failure of the infrastructure around the device, not of the device or of the request: it is retriable, and a repeat succeeds once the store is back. It is raised only by a worker whose lease coordinator keeps its
	/// leases in a store, and not for the operations that only read (a configuration read, a probe, a detection of the device type), which continue under the limit of the worker instead. Every other operation is refused,
	/// because it can change the device. The activity that probes or detects a device does not report this failure as a device that is not connected: the device was never contacted.
	/// </remarks>
	public const string LEASE_STORE_UNAVAILABLE = "LeaseStoreUnavailable";

	/// <summary>A regular expression that reads or judges the device output ran out of match time, and the library reports that failure as not retriable, because what had been sent to the device may have taken effect.</summary>
	/// <remarks>
	/// The expression belongs to the driver or to the prompt of the platform; one of the request's own is <see cref="UNSUPPORTED"/>. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>: what the device did with what was sent is not known, and the same output can make the same
	/// expression slow again, so read the device before sending it again. A pattern that runs out of time where the library still calls the failure retriable is <see cref="READ_FAILED"/>: while only reading, on the guard read of a configuration send, and on a command declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>),
	/// which the reads of the product's own orchestrations are. One that runs out of time after a commit line was
	/// written is <see cref="COMMIT_OUTCOME_UNKNOWN"/>.
	/// </remarks>
	public const string PATTERN_TIMEOUT = "PatternTimeout";

	/// <summary>A read from the device failed and the library reports the failure as not retriable: the reply is incomplete, or what had been sent to the device may have taken effect.</summary>
	/// <remarks>
	/// The output stopped at the pager of the device or at the question of a missing argument, or a read failed after something that changes the device was sent. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>:
	/// read the device before sending it again. The reads that the product's own orchestrations make (the guard check and the verification of a configuration push, the port reads of port-down) are declared as reads, and one whose reply came back incomplete is
	/// repeated within their bound, because they only read. A pattern that ran out of match time is <see cref="PATTERN_TIMEOUT"/> instead, and a read that exceeded its time is <see cref="TIMEOUT"/> or <see cref="TIMEOUT_AFTER_CHANGE"/>.
	/// </remarks>
	public const string READ_INCOMPLETE = "ReadIncomplete";

	/// <summary>A timeout after something that may change the device had been sent, or may have been sent, so the device may have acted on it.</summary>
	/// <remarks>
	/// A configuration line, a save, or a command that was not declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>) had been sent and a read ran out of time. A command activity reports it for its own time limit too (also on a body that never let go), and for a timeout that is not the library's
	/// (a parser of the host that gives up, say), whenever the command is not declared as reading, whether or not anything had been sent by then. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>: read the device before sending
	/// anything again. A timeout of the library before such a send, one of a call that only reads, and the time limit of any other activity are <see cref="TIMEOUT"/>; one after a commit line was written is <see cref="COMMIT_OUTCOME_UNKNOWN"/>.
	/// </remarks>
	public const string TIMEOUT_AFTER_CHANGE = "TimeoutAfterChange";

	/// <summary>The connection to the device was lost after something that may change the device had been sent.</summary>
	/// <remarks>
	/// Typically a write that failed. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>: read the device before sending anything again. A connection that could not be opened, or one lost before such a write, is
	/// <see cref="CONNECT_FAILED"/>; a channel that the device closed while a reply was read is <see cref="READ_INCOMPLETE"/> after such a write.
	/// </remarks>
	public const string CONNECTION_LOST_AFTER_CHANGE = "ConnectionLostAfterChange";

	/// <summary>The prompt of the device was not found again after something that may change the device had been sent.</summary>
	/// <remarks>
	/// Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>: read the device before sending anything again. A prompt that was not found before such a write is <see cref="PROMPT_NOT_FOUND"/>.
	/// </remarks>
	public const string PROMPT_LOST_AFTER_CHANGE = "PromptLostAfterChange";

	/// <summary>The output of a command that may have changed the device was parsed with a template that did not match it.</summary>
	/// <remarks>
	/// The command was sent and was not declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>), and its output was read; only the parse failed, for the causes of <see cref="PARSE_FAILED"/>. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>,
	/// because running the activity again sends the command again: read the device first.
	/// </remarks>
	public const string PARSE_FAILED_AFTER_CHANGE = "ParseFailedAfterChange";

	/// <summary>A command that may have changed the device failed for a reason that could not be classified.</summary>
	/// <remarks>
	/// The command was not declared as reading (<see cref="DeviceCommandRequestV2.Intent"/>), and what had been sent by the time of the failure is not known. The failures are those of <see cref="UNKNOWN"/>, for example a parser of the host that throws, except the ones that the library says can be repeated or left the device untouched.
	/// Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>: read the device before sending anything again.
	/// </remarks>
	public const string UNKNOWN_AFTER_CHANGE = "UnknownAfterChange";

	/// <summary>The device refused a request of an identity that it had authenticated: the identity is known and the request is not permitted for it.</summary>
	/// <remarks>
	/// Not <see cref="AUTH_FAILED"/>: the credentials were accepted, so repeating or changing them does not help, and the refusal must not count as a credential refusal. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>.
	/// </remarks>
	public const string AUTHORIZATION_DENIED = "AuthorizationDenied";

	/// <summary>The device sent something that breaks the rules of the protocol: a malformed message, a reply that violates the schema, an unexpected message, or a message that cannot be decoded.</summary>
	/// <remarks>
	/// What the device did with the request is not known, so a repeat is not safe by itself. Not retried by a policy built on <c>NetTillerFailure.IsNonRetriable</c>.
	/// </remarks>
	public const string PROTOCOL_ERROR = "ProtocolError";

	private static readonly FrozenSet<string> _all = FrozenSet.ToFrozenSet(
		[
			AUTH_FAILED,
			CONNECT_FAILED,
			HOST_KEY_REJECTED,
			TIMEOUT,
			PROMPT_NOT_FOUND,
			CONFIG_REJECTED,
			COMMAND_REJECTED,
			DEVICE_BUSY,
			UNSUPPORTED,
			TEMPLATE_NOT_FOUND,
			PARSE_FAILED,
			TRANSFER_FAILED,
			VERIFY_FAILED,
			UNKNOWN,
			COMMIT_OUTCOME_UNKNOWN,
			OUTPUT_LIMIT_EXCEEDED,
			READ_FAILED,
			LEASE_STORE_UNAVAILABLE,
			AUTHORIZATION_DENIED,
			PROTOCOL_ERROR,
			PATTERN_TIMEOUT,
			READ_INCOMPLETE,
			TIMEOUT_AFTER_CHANGE,
			CONNECTION_LOST_AFTER_CHANGE,
			PROMPT_LOST_AFTER_CHANGE,
			PARSE_FAILED_AFTER_CHANGE,
			UNKNOWN_AFTER_CHANGE,
		],
		StringComparer.Ordinal);

	/// <summary>
	/// Determines whether <paramref name="code"/> is one of the codes defined by this class.
	/// </summary>
	/// <param name="code">The code to test.</param>
	/// <returns><see langword="true"/> if <paramref name="code"/> is a defined code (ordinal comparison); otherwise, <see langword="false"/>.</returns>
	public static bool IsKnown(string? code) => code is not null && _all.Contains(code);
}
