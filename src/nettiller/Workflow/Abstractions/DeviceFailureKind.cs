// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// The category of a device failure that a step reports in its result, as data that a workflow can branch on without reading a message or an error code.
/// </summary>
/// <remarks>
/// <para>
/// The members from <see cref="Unknown"/> to <see cref="ProtocolError"/> mirror, name for name and value for value, the failure categories that the NetTiller library assigns to its own exceptions
/// (<c>NetTillerFailureKind</c>). The mirror lives here because this contract project references no NetTiller package, and a test of the worker pins that the two lists stay in step: a category that the
/// library adds later has no member here until the worker maps it, and that test fails until it does. The library does not guess the category from a message: the step layer reads it from the data of
/// the exception, so a category is as stable as the library's own classification.
/// </para>
/// <para>
/// <see cref="StepTimeout"/> is the one member the step layer adds: it is the failure that the step raises itself when its own time limit elapses (the step executor links that limit with the engine's
/// cancellation token and reports a fired limit as a failure, as opposed to a cancellation from the engine), and no library exception stands for it. A result carries <see langword="null"/> instead of a category when the failure did not come from the library at all: a command whose output
/// matched the request's error pattern (<see cref="DeviceErrorCodes.COMMAND_REJECTED"/>) or a parse that did not succeed. The <see cref="DeviceErrorCodes"/> value stays the coarse, stable code for those.
/// </para>
/// <para>
/// The values are stable. New values may be added in later versions, so a consumer that switches over them needs a default arm.
/// </para>
/// </remarks>
/// <seealso cref="DeviceErrorCodes"/>
/// <seealso cref="DeviceCommandResultV2"/>
public enum DeviceFailureKind
{
	/// <summary>The failure is not classified: an unexpected error, or one raised by code that does not know a better category.</summary>
	Unknown = 0,

	/// <summary>The connection to the device could not be opened, or it was lost.</summary>
	ConnectFailed = 1,

	/// <summary>The connection was not established within the connection timeout.</summary>
	ConnectTimeout = 2,

	/// <summary>The device rejected the credentials, or its privileged mode refused the secret.</summary>
	AuthenticationFailed = 3,

	/// <summary>The host key the device presented was not accepted.</summary>
	HostKeyRejected = 4,

	/// <summary>Reading from the device failed for a reason other than a timeout or the output limit: the channel closed mid-read, or a pattern could not be evaluated.</summary>
	ReadFailed = 5,

	/// <summary>The device did not answer within the read timeout.</summary>
	ReadTimeout = 6,

	/// <summary>The device sent more text than the output limit allows; the same command floods the same buffer again.</summary>
	OutputLimitExceeded = 7,

	/// <summary>No device prompt could be found.</summary>
	PromptNotFound = 8,

	/// <summary>The session could not enter or leave a configuration mode.</summary>
	ModeChangeFailed = 9,

	/// <summary>The device rejected configuration: a line, a commit, a save, or a configuration retrieval.</summary>
	ConfigRejected = 10,

	/// <summary>The commit was sent and its outcome is not known, or it completed and a later step failed.</summary>
	CommitOutcomeUnknown = 11,

	/// <summary>The device, or the slot that guards it, is occupied.</summary>
	DeviceBusy = 12,

	/// <summary>The request cannot be carried out by this platform or with these options.</summary>
	Unsupported = 13,

	/// <summary>A file transfer failed.</summary>
	FileTransferFailed = 14,

	/// <summary>The lease store behind the lease coordinator could not be reached, so no lease was granted.</summary>
	LeaseStoreUnavailable = 15,

	/// <summary>A connection guard refused the connection attempt because earlier credential refusals of the device or its credential domain reached the lockout limit, so the device was not contacted. The result keeps the <see cref="DeviceErrorCodes.AUTH_FAILED"/> error code of an authentication failure; this category tells the refusal of the guard apart from a refusal by the device.</summary>
	LockoutGuard = 16,

	/// <summary>The device refused an identity that it had authenticated: the request is not permitted for it. Not a credential refusal, so it does not count toward a lockout limit.</summary>
	AuthorizationDenied = 17,

	/// <summary>The device sent something that breaks the rules of the protocol: a malformed message, a reply that violates the schema, an unexpected message, or a message that cannot be decoded.</summary>
	ProtocolError = 18,

	/// <summary>The step's own time limit elapsed before the library finished (see <see cref="DeviceErrorCodes.TIMEOUT"/>). It is not a category of the library.</summary>
	StepTimeout = 100,
}
