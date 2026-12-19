// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The category of a failure raised by NetTiller, as data that a caller can branch on without matching exception types or message text.
/// </summary>
/// <remarks>
/// <para>
/// Every <see cref="NetTillerException"/> reports one value through <see cref="NetTillerException.FailureKind"/>. The value is derived from the exception type (and, for a few types,
/// from data the exception carries) by one internal table, so a throw site does not pick it. A throw site that knows more than the type says refines it with an object initializer.
/// </para>
/// <para>
/// The values are stable. New values may be added in later versions, so a caller that switches over them needs a default arm.
/// </para>
/// </remarks>
public enum NetTillerFailureKind
{
	/// <summary>The failure is not classified: an exception that is a plain <see cref="NetTillerException"/>, or one raised by code that does not know a better category.</summary>
	Unknown = 0,

	/// <summary>The connection to the device could not be opened, or it was lost (<see cref="DeviceConnectionException"/>), including a peer that closed before it sent its banner.</summary>
	ConnectFailed = 1,

	/// <summary>The connection was not established within the connection timeout (<see cref="DeviceConnectTimeoutException"/>).</summary>
	ConnectTimeout = 2,

	/// <summary>The device rejected the credentials, or its privileged mode refused the secret (<see cref="DeviceAuthenticationException"/>, <see cref="DeviceModeException"/> for the enable mode).</summary>
	AuthenticationFailed = 3,

	/// <summary>The host key the device presented was not accepted (<see cref="DeviceHostKeyException"/>).</summary>
	HostKeyRejected = 4,

	/// <summary>Reading from the device failed for a reason other than the two below (<see cref="DeviceReadException"/>): the channel closed mid-read, or a pattern could not be evaluated.</summary>
	ReadFailed = 5,

	/// <summary>The device did not answer within the read timeout (<see cref="DeviceReadTimeoutException"/>).</summary>
	ReadTimeout = 6,

	/// <summary>The device sent more text than the output limit allows (<see cref="DeviceOutputLimitExceededException"/>); the same command floods the same buffer again.</summary>
	OutputLimitExceeded = 7,

	/// <summary>No device prompt could be found (<see cref="DevicePromptNotFoundException"/>).</summary>
	PromptNotFound = 8,

	/// <summary>The session could not enter or leave a configuration mode (<see cref="DeviceModeException"/>).</summary>
	ModeChangeFailed = 9,

	/// <summary>The device rejected configuration: a line, a commit, a save, or a configuration retrieval (<see cref="DeviceConfigException"/>).</summary>
	ConfigRejected = 10,

	/// <summary>The commit was sent and its outcome is not known, or it completed and a later step failed (<see cref="DeviceCommitOutcomeUnknownException"/>).</summary>
	CommitOutcomeUnknown = 11,

	/// <summary>The device, or the slot that guards it, is occupied (<see cref="DeviceBusyException"/>).</summary>
	DeviceBusy = 12,

	/// <summary>The request cannot be carried out by this platform or with these options (<see cref="DeviceUnsupportedException"/>).</summary>
	Unsupported = 13,

	/// <summary>A file transfer failed (<see cref="DeviceFileTransferException"/>).</summary>
	FileTransferFailed = 14,

	/// <summary>The lease store behind the lease coordinator could not be reached, so no lease was granted (<see cref="DeviceLeaseStoreException"/>).</summary>
	LeaseStoreUnavailable = 15,

	/// <summary>A connection guard refused the connection attempt because earlier credential refusals of the device or its
	/// credential domain reached the lockout limit (a <see cref="DeviceAuthenticationException"/> with this kind), so the
	/// device was not contacted and the account is not put at risk of being locked.</summary>
	LockoutGuard = 16,

	/// <summary>The device refused an identity that it had authenticated: the request is not permitted for it (<see cref="DeviceAuthorizationException"/>).</summary>
	/// <remarks>
	/// This is a kind of its own and not an <see cref="AuthenticationFailed"/>, because authentication failures count toward the lockout limit of the connection guard: a permission-denied
	/// write classified as an authentication failure would lock the account after a few denied attempts. The device answered, so the circuit breaker treats the failure as an answer.
	/// </remarks>
	AuthorizationDenied = 17,

	/// <summary>The device sent something that breaks the rules of the protocol: a malformed hello or frame, a reply that violates the schema, an unexpected message, or a message that cannot be decoded (<see cref="DeviceProtocolException"/>).</summary>
	ProtocolError = 18,
}
