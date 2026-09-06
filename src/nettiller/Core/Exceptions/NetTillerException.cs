// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The base type of every error raised by NetTiller.
/// </summary>
/// <remarks>
/// <para>
/// Catching this type handles every failure that NetTiller itself raises. The derived types separate connection failures (<see cref="DeviceConnectionException"/> with
/// <see cref="DeviceAuthenticationException"/>, <see cref="DeviceHostKeyException"/>, and <see cref="DeviceConnectTimeoutException"/>), read failures
/// (<see cref="DeviceReadException"/> with <see cref="DeviceReadTimeoutException"/> and <see cref="DeviceOutputLimitExceededException"/>, and
/// <see cref="DevicePromptNotFoundException"/>), configuration failures (<see cref="DeviceConfigException"/>, <see cref="DeviceModeException"/>,
/// <see cref="DeviceCommitOutcomeUnknownException"/>), and the remaining refusals (<see cref="DeviceBusyException"/>, <see cref="DeviceUnsupportedException"/>,
/// <see cref="DeviceFileTransferException"/>, <see cref="DeviceLeaseStoreException"/>). A cancellation is not a <see cref="NetTillerException"/>: it surfaces as an <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// Messages that the engine raises name only a category, an endpoint, or a device type. They never quote device output, a command or configuration line, or a credential,
/// because any of them can hold a secret and exception text reaches logs and workflow history. Data that a caller may need is exposed through dedicated properties
/// of the derived types (for example <see cref="DeviceReadTimeoutException.PartialOutput"/>), so the decision to record it stays with the caller.
/// </para>
/// <para>
/// The workflow steps translate each type into a stable error code with a retriable or non-retriable classification; that mapping belongs to the workflow layer and is not
/// part of this type.
/// </para>
/// <para>
/// Every exception also reports its classification as data: <see cref="FailureKind"/>, <see cref="IsRetriable"/>, and <see cref="DeviceStateImpact"/>. The values come from one internal
/// table keyed by the exception type, so a throw site passes nothing. Code that knows more than the type says (a transport that raises <see cref="DeviceConnectionException"/> before
/// anything was sent, a failure after something that changes the device was sent) overrides a value with an object initializer.
/// </para>
/// </remarks>
public class NetTillerException : Exception
{
	private NetTillerFailureKind? _failureKind;

	private bool? _isRetriable;

	private DeviceStateImpact? _deviceStateImpact;

	/// <summary>Initializes a new instance of the <see cref="NetTillerException"/> class.</summary>
	public NetTillerException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NetTillerException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public NetTillerException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NetTillerException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public NetTillerException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the category of the failure.</summary>
	/// <value>The value an object initializer set, otherwise the value of the classification table for the type of this exception (<see cref="NetTillerFailureKind.Unknown"/> for a plain <see cref="NetTillerException"/>).</value>
	/// <remarks>The value is read from the table every time until it is set, so data an exception receives after construction (for example <see cref="DeviceModeException.Kind"/>) is taken into account.</remarks>
	public NetTillerFailureKind FailureKind
	{
		get => _failureKind ?? NetTillerFailureTable.Of(this).Kind;
		init => _failureKind = value;
	}

	/// <summary>Gets whether repeating the failed operation can succeed.</summary>
	/// <value>The value an object initializer set, otherwise the value of the classification table.</value>
	/// <remarks>
	/// <para>
	/// A retriable failure is transient (a connection that dropped, a device that was busy, a read that timed out); a non-retriable one is deterministic or dangerous to repeat (rejected
	/// credentials, a rejected configuration line, a commit whose outcome is unknown, output that exceeds the limit). The default for an unclassified exception is
	/// <see langword="false"/>.
	/// </para>
	/// <para>
	/// Once a session operation has sent something that may change the device (a command of the caller that is not declared
	/// as reading with <c>CommandOptions.Intent</c>, because the session never reads the text to decide, a configuration
	/// line, a commit, a save, a write of a driver operation, a raw write, or a command of a file transfer that changes the
	/// device), no failure of that operation is retriable, whatever its type
	/// says, and its impact is not <see cref="DeviceStateImpact.None"/> unless the device itself confirmed that it holds nothing of what was sent. A later failure of a command batch, or of an operation of the caller's own, is judged by what had been sent before it.
	/// </para>
	/// <para>
	/// A call that only reads (a command declared as reading, a configuration retrieval, with a command of the caller too, a probe, a detection, a commit check) keeps the retriability of its type. Retriable does not mean safe to retry: a caller that repeats operations which are
	/// not idempotent checks <see cref="DeviceStateImpact"/> as well and retries blindly only when it is <see cref="DeviceStateImpact.None"/>.
	/// </para>
	/// </remarks>
	public bool IsRetriable
	{
		get => _isRetriable ?? NetTillerFailureTable.Of(this).IsRetriable;
		init => _isRetriable = value;
	}

	/// <summary>Gets what the failed operation did to the state of the device, as far as NetTiller can tell.</summary>
	/// <value>The value an object initializer set, otherwise the value of the classification table. Derived from the data
	/// of the exception where the type alone is not enough (<see cref="DeviceConfigException.RetainedLineCount"/>,
	/// <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>, <see cref="DeviceModeException.Kind"/>).</value>
	public DeviceStateImpact DeviceStateImpact
	{
		get => _deviceStateImpact ?? NetTillerFailureTable.Of(this).Impact;
		init => _deviceStateImpact = value;
	}

	/// <summary>Marks the failure of an operation that had sent something that changes the device: repeating it is not known to be safe, and the device is not known to be untouched.</summary>
	/// <remarks>
	/// The judgement of the device itself (<see cref="DeviceConfigException"/>) already says both: it is never retriable, and its impact follows from what the device holds. Any other failure stops being retriable, and an impact of
	/// <see cref="DeviceStateImpact.None"/> that comes from the type alone becomes <see cref="DeviceStateImpact.Unknown"/>. An impact that was set where the failure was raised (a line that the write gate refused, with what the device
	/// holds) is kept.
	/// </remarks>
	internal void MarkAfterChange()
	{
		if (this is DeviceConfigException)
		{
			return;
		}

		_isRetriable = false;
		if (_deviceStateImpact is null && DeviceStateImpact == DeviceStateImpact.None)
		{
			_deviceStateImpact = DeviceStateImpact.Unknown;
		}
	}
}
