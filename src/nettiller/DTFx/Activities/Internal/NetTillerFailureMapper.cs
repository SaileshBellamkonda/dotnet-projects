// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Maps Core and runtime exceptions to <see cref="DeviceErrorCodes"/> values, to the failure data of a result, and to raw diagnostic messages.
/// </summary>
/// <remarks>
/// <para>
/// This class is the one table of the activity layer that turns a failure into data. <see cref="CodeFor"/> chooses the coarse, stable <see cref="DeviceErrorCodes"/> value that the
/// <c>[NT:Code]</c> reason carries. <see cref="DataFor"/> and <see cref="KindForTypeName"/> choose the <see cref="DeviceFailureKind"/>, the retry flag and the impact on the device that a result
/// carries: they are read from the data that the NetTiller library puts on its own exceptions (<see cref="NetTillerException.FailureKind"/>, <see cref="NetTillerException.IsRetriable"/>,
/// <see cref="NetTillerException.DeviceStateImpact"/>), never from message text, so the library's classification is the single source and a new rule of its own reaches the results without a
/// second table here.
/// </para>
/// <para>
/// The retry flag of a result and the retry class of its code (<see cref="NetTillerFailure.IsNonRetriableCode"/>, which an orchestration's retry policy reads) are two views of one fact and agree for every
/// library exception except two deliberate rows. A plain <see cref="NetTillerException"/> with no better type is not retriable by the library but maps to <see cref="DeviceErrorCodes.UNKNOWN"/>, which
/// the retry policy treats as retriable because nothing says that a retry cannot help. A <see cref="DeviceModeException"/> that is not an enable failure is
/// <see cref="NetTillerFailureKind.ModeChangeFailed"/> in the library and <see cref="DeviceErrorCodes.CONFIG_REJECTED"/> here, which is the coarse code that was always used for it.
/// </para>
/// </remarks>
internal static class NetTillerFailureMapper
{
	/// <summary>
	/// The message of a regular expression that timed out while a pattern the request supplied was evaluated against device output.
	/// </summary>
	/// <remarks>Only for a pattern of the request (see <see cref="NetTillerPatterns.TimedOutOnRequestPattern"/>): a pattern of the driver or the prompt is not the request's doing, and the request cannot be blamed for it.</remarks>
	internal const string REGEX_TIMEOUT_MESSAGE = "A regular expression took too long to evaluate against the device output, so the request's error or expect pattern is too expensive for it. Simplify the pattern; repeating the request cannot help.";

	/// <summary>
	/// The message of a regular expression that timed out while a pattern of the driver or of the prompt was evaluated against device output.
	/// </summary>
	internal const string DRIVER_REGEX_TIMEOUT_MESSAGE = "A regular expression that the worker uses to read the device output took too long to evaluate, so the read was stopped. The device output is unusually large or malformed for it. The request's own patterns are not the cause.";

	/// <summary>
	/// The message of a commit that completed and was followed by a failing step in the same call.
	/// </summary>
	internal const string COMMIT_CONFIRMED_MESSAGE = "The commit completed but a later step failed (for example leaving configuration mode or saving), so the change is on the device. Do not retry or roll it back blindly; read the device configuration back to verify it.";

	/// <summary>
	/// Classifies an exception.
	/// </summary>
	/// <param name="exception">The exception to classify.</param>
	/// <param name="classifier">The classifiers of failures of the container, or <see langword="null"/> for none; they decide the code of an exception that this method does not know by type.</param>
	/// <returns>The matching <see cref="DeviceErrorCodes"/> value; <see cref="DeviceErrorCodes.UNKNOWN"/> when the exception is not recognized.</returns>
	/// <remarks>
	/// <para>
	/// Derived types must precede their bases in the pattern list; the compiler rejects an unreachable arm.
	/// </para>
	/// <para>
	/// A <see cref="DeviceCommitOutcomeUnknownException"/> maps to <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, which is
	/// non-retriable: the commit may already be applied, so an orchestration must verify the device state before it sends the change
	/// again. It is deliberately not a read timeout (<see cref="DeviceErrorCodes.TIMEOUT"/> is retriable).
	/// </para>
	/// <para>
	/// A timeout, a lost connection or a lost prompt that came after something that may change the device was sent, which the library reports as not retriable, is <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/>,
	/// <see cref="DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE"/> or <see cref="DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE"/> (all non-retriable) instead of the code of its type. A channel that the device closed while a reply was read is
	/// <see cref="DeviceErrorCodes.READ_INCOMPLETE"/> then.
	/// </para>
	/// <para>
	/// A <see cref="NetTillerRequestException"/> is a deterministic answer to the request and maps to <see cref="DeviceErrorCodes.UNSUPPORTED"/>
	/// (non-retriable): the activity found the request unusable, such as a request pattern that is not a regular expression, or one that is too
	/// expensive for the output (the activity converts that timeout, see <see cref="NetTillerPatterns.TimedOutOnRequestPattern"/>). A
	/// <see cref="DeviceReadException"/> whose inner exception is a <see cref="RegexMatchTimeoutException"/> that the activity did not convert timed out on
	/// a pattern of the driver or of the prompt, which is not the request's doing. When the library reports it as not retriable (<see cref="NetTillerException.IsRetriable"/>), because what had been sent may have taken effect, it is
	/// <see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/> (non-retriable). Every other <see cref="DeviceReadException"/> that is neither a timeout nor an output-limit failure is <see cref="DeviceErrorCodes.READ_INCOMPLETE"/> (non-retriable) when the library reports it as not retriable (a reply that stopped at a pager, a read that failed after something that changes the device was sent), and an ordinary read failure, <see cref="DeviceErrorCodes.READ_FAILED"/> (retriable), otherwise (a channel that the device closed while the call only read, for example).
	/// A <see cref="DeviceOutputLimitExceededException"/> (the device sent more than the buffer limit, which the same command does again on a retry)
	/// maps to <see cref="DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED"/> (non-retriable); when it is only the inner exception of a
	/// <see cref="DeviceCommitOutcomeUnknownException"/> the outcome stays <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>.
	/// </para>
	/// <para>
	/// An <see cref="ArgumentException"/> is deliberately not mapped: the activities check what Core would refuse (control characters, negative timeouts, blank paths, no lines) before
	/// they call it, with the same rule, and answer <see cref="DeviceErrorCodes.UNSUPPORTED"/> themselves (<see cref="NetTillerRequestValidation"/>: a request that no retry can fix must never
	/// reach the retry policy as an unclassified argument exception), so one that still escapes is a defect (a driver factory of the host that throws, an argument the activities did not
	/// check) and stays <see cref="DeviceErrorCodes.UNKNOWN"/>, which the failure log reports with its exception.
	/// </para>
	/// <para>
	/// A <see cref="DeviceModeException"/> is deterministic and never retriable: failing to enter enable mode
	/// (<see cref="DeviceModeKind.Enable"/>, a wrong or missing enable secret) is <see cref="DeviceErrorCodes.AUTH_FAILED"/>, so a
	/// retry cannot lock the account; every other mode failure (configuration mode could not be entered or left) is
	/// <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>.
	/// </para>
	/// <para>
	/// An exception that is not mapped by its type above is asked of <paramref name="classifier"/> (<see cref="IFailureClassifier"/>, the chain of the container) and gets the code of the category the classifier
	/// reports (<see cref="CodeOf"/>), or <see cref="DeviceErrorCodes.UNKNOWN"/> when there is no classifier or none knows it. A classifier is never asked about an exception that this method knows, so it cannot
	/// change the code of a failure of the library, a timeout or a cancellation.
	/// </para>
	/// </remarks>
	public static string CodeFor(Exception exception, IFailureClassifier? classifier = null)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (AfterChangeCodeOf(exception) is { } afterChange)
		{
			return afterChange;
		}

		return exception switch
		{
			DeviceAuthenticationException => DeviceErrorCodes.AUTH_FAILED,
			DeviceHostKeyException => DeviceErrorCodes.HOST_KEY_REJECTED,
			DeviceConnectTimeoutException => DeviceErrorCodes.TIMEOUT,
			DeviceConnectionException => DeviceErrorCodes.CONNECT_FAILED,
			DeviceReadTimeoutException => DeviceErrorCodes.TIMEOUT,
			DeviceOutputLimitExceededException => DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED,
			DeviceCommitOutcomeUnknownException => DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
			DevicePromptNotFoundException => DeviceErrorCodes.PROMPT_NOT_FOUND,
			DeviceReadException { InnerException: RegexMatchTimeoutException, IsRetriable: false } => DeviceErrorCodes.PATTERN_TIMEOUT,
			DeviceReadException { IsRetriable: false } => DeviceErrorCodes.READ_INCOMPLETE,
			DeviceReadException => DeviceErrorCodes.READ_FAILED,
			DeviceModeException { Kind: DeviceModeKind.Enable } => DeviceErrorCodes.AUTH_FAILED,
			DeviceModeException => DeviceErrorCodes.CONFIG_REJECTED,
			DeviceConfigException => DeviceErrorCodes.CONFIG_REJECTED,
			DeviceBusyException => DeviceErrorCodes.DEVICE_BUSY,
			DeviceLeaseStoreException => DeviceErrorCodes.LEASE_STORE_UNAVAILABLE,
			DeviceAuthorizationException => DeviceErrorCodes.AUTHORIZATION_DENIED,
			DeviceProtocolException => DeviceErrorCodes.PROTOCOL_ERROR,
			DeviceUnsupportedException => DeviceErrorCodes.UNSUPPORTED,
			NetTillerRequestException => DeviceErrorCodes.UNSUPPORTED,
			DeviceFileTransferException => DeviceErrorCodes.TRANSFER_FAILED,
			TimeoutException => DeviceErrorCodes.TIMEOUT,
			OperationCanceledException => DeviceErrorCodes.TIMEOUT,
			_ when ClassificationOf(exception, classifier) is { } classification => CodeOf(classification.Kind),
			_ => DeviceErrorCodes.UNKNOWN,
		};
	}

	// The one place that decides that a timeout, a lost connection or a lost prompt came after something that may change the device was sent. The signal is the library's own: from such a write on it reports a failure whose type is retriable
	// as not retriable, and never as one that left the device untouched. A failure that a transport raised before it sent anything keeps the impact None and its ordinary code, and a refused login or host key is judged by its type.
	private static string? AfterChangeCodeOf(Exception exception)
	{
		if (exception is not NetTillerException { IsRetriable: false, DeviceStateImpact: not DeviceStateImpact.None })
		{
			return null;
		}

		return exception switch
		{
			DeviceAuthenticationException or DeviceHostKeyException => null,
			DeviceConnectTimeoutException or DeviceReadTimeoutException => DeviceErrorCodes.TIMEOUT_AFTER_CHANGE,
			DeviceConnectionException => DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE,
			DevicePromptNotFoundException => DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE,
			_ => null,
		};
	}

	/// <summary>
	/// Classifies the failure category Core reports on a probe result.
	/// </summary>
	/// <param name="errorKind">The exception type name Core reports, or <see langword="null"/>.</param>
	/// <remarks>
	/// A probe never enters configuration mode, and it only reports a type name (not <see cref="DeviceModeException.Kind"/>), so a
	/// <see cref="DeviceModeException"/> in a probe is the privileged-mode step of the driver's session preparation (for example the
	/// ASA's enable) failing: <see cref="DeviceErrorCodes.AUTH_FAILED"/>, non-retriable, like an enable failure anywhere else.
	/// </remarks>
	/// <returns>
	/// A <see cref="DeviceErrorCodes"/> value: <see cref="DeviceErrorCodes.CONNECT_FAILED"/> when <paramref name="errorKind"/>
	/// is <see langword="null"/> or empty, and <see cref="DeviceErrorCodes.UNKNOWN"/> when it is not recognized.
	/// </returns>
	public static string CodeForKind(string? errorKind)
	{
		if (string.IsNullOrWhiteSpace(errorKind))
		{
			return DeviceErrorCodes.CONNECT_FAILED;
		}

		int separator = errorKind.LastIndexOf('.');
		string typeName = separator >= 0 ? errorKind[(separator + 1)..] : errorKind;

		return typeName switch
		{
			nameof(DeviceAuthenticationException) => DeviceErrorCodes.AUTH_FAILED,
			nameof(DeviceHostKeyException) => DeviceErrorCodes.HOST_KEY_REJECTED,
			nameof(DeviceConnectTimeoutException) => DeviceErrorCodes.TIMEOUT,
			nameof(DeviceConnectionException) => DeviceErrorCodes.CONNECT_FAILED,
			nameof(DeviceReadTimeoutException) => DeviceErrorCodes.TIMEOUT,
			nameof(DeviceOutputLimitExceededException) => DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED,
			nameof(DeviceCommitOutcomeUnknownException) => DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
			nameof(DevicePromptNotFoundException) => DeviceErrorCodes.PROMPT_NOT_FOUND,
			nameof(DeviceReadException) => DeviceErrorCodes.READ_FAILED,
			nameof(DeviceModeException) => DeviceErrorCodes.AUTH_FAILED,
			nameof(DeviceBusyException) => DeviceErrorCodes.DEVICE_BUSY,
			nameof(DeviceLeaseStoreException) => DeviceErrorCodes.LEASE_STORE_UNAVAILABLE,
			nameof(DeviceAuthorizationException) => DeviceErrorCodes.AUTHORIZATION_DENIED,
			nameof(DeviceProtocolException) => DeviceErrorCodes.PROTOCOL_ERROR,
			nameof(DeviceUnsupportedException) => DeviceErrorCodes.UNSUPPORTED,
			nameof(TimeoutException) => DeviceErrorCodes.TIMEOUT,
			nameof(OperationCanceledException) => DeviceErrorCodes.TIMEOUT,
			_ when DeviceErrorCodes.IsKnown(typeName) => typeName,
			_ => DeviceErrorCodes.UNKNOWN,
		};
	}

	/// <summary>
	/// Reads the failure data that a result carries from an exception.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="code">The code that <see cref="CodeFor"/> (or an operation-specific classifier) chose for it; the retry class of a failure that did not come from the library is derived from it.</param>
	/// <param name="classifier">The classifiers of failures of the container, or <see langword="null"/> for none; they decide the data of an exception that is not an exception of the library.</param>
	/// <returns>
	/// For a <see cref="NetTillerException"/>, its own kind, retry flag and impact. For a <see cref="NetTillerRequestException"/> (the activity refused the request before it called the library),
	/// <see cref="DeviceFailureKind.Unsupported"/>, not retriable, and <see cref="DeviceStateImpact.None"/>. For any other exception, <see cref="DeviceFailureKind.Unknown"/>, the retry class of
	/// <paramref name="code"/>, and <see cref="DeviceStateImpact.Unknown"/>: nothing is known about what it did, unless <paramref name="classifier"/> knows the exception, in which case the data is its classification.
	/// </returns>
	public static FailureData DataFor(Exception exception, string code, IFailureClassifier? classifier = null)
	{
		ArgumentNullException.ThrowIfNull(exception);
		ArgumentNullException.ThrowIfNull(code);

		return exception switch
		{
			NetTillerException library => new(KindOf(library.FailureKind), library.IsRetriable, library.DeviceStateImpact),
			NetTillerRequestException => new(DeviceFailureKind.Unsupported, IsRetriable: false, DeviceStateImpact.None),
			_ when ClassificationOf(exception, classifier) is { } classification => new(KindOf(classification.Kind), classification.IsRetriable, classification.Impact),
			_ => new(DeviceFailureKind.Unknown, !NetTillerFailure.IsNonRetriableCode(code), DeviceStateImpact.Unknown),
		};
	}

	/// <summary>
	/// Maps a failure category of the library to the category of the contract.
	/// </summary>
	/// <param name="kind">The library's category.</param>
	/// <returns>The member of <see cref="DeviceFailureKind"/> with the same name; <see cref="DeviceFailureKind.Unknown"/> for a category that this version does not know.</returns>
	/// <remarks>
	/// The arms are written out instead of cast so that a category the library adds does not silently leak into a result as a number: it maps to <see cref="DeviceFailureKind.Unknown"/> until it is added here,
	/// and a test that walks every value of the library's enum fails until it is.
	/// </remarks>
	public static DeviceFailureKind KindOf(NetTillerFailureKind kind) => kind switch
	{
		NetTillerFailureKind.Unknown => DeviceFailureKind.Unknown,
		NetTillerFailureKind.ConnectFailed => DeviceFailureKind.ConnectFailed,
		NetTillerFailureKind.ConnectTimeout => DeviceFailureKind.ConnectTimeout,
		NetTillerFailureKind.AuthenticationFailed => DeviceFailureKind.AuthenticationFailed,
		NetTillerFailureKind.HostKeyRejected => DeviceFailureKind.HostKeyRejected,
		NetTillerFailureKind.ReadFailed => DeviceFailureKind.ReadFailed,
		NetTillerFailureKind.ReadTimeout => DeviceFailureKind.ReadTimeout,
		NetTillerFailureKind.OutputLimitExceeded => DeviceFailureKind.OutputLimitExceeded,
		NetTillerFailureKind.PromptNotFound => DeviceFailureKind.PromptNotFound,
		NetTillerFailureKind.ModeChangeFailed => DeviceFailureKind.ModeChangeFailed,
		NetTillerFailureKind.ConfigRejected => DeviceFailureKind.ConfigRejected,
		NetTillerFailureKind.CommitOutcomeUnknown => DeviceFailureKind.CommitOutcomeUnknown,
		NetTillerFailureKind.DeviceBusy => DeviceFailureKind.DeviceBusy,
		NetTillerFailureKind.Unsupported => DeviceFailureKind.Unsupported,
		NetTillerFailureKind.FileTransferFailed => DeviceFailureKind.FileTransferFailed,
		NetTillerFailureKind.LeaseStoreUnavailable => DeviceFailureKind.LeaseStoreUnavailable,
		NetTillerFailureKind.LockoutGuard => DeviceFailureKind.LockoutGuard,
		NetTillerFailureKind.AuthorizationDenied => DeviceFailureKind.AuthorizationDenied,
		NetTillerFailureKind.ProtocolError => DeviceFailureKind.ProtocolError,
		_ => DeviceFailureKind.Unknown,
	};

	/// <summary>
	/// Classifies the failure category that Core reports on a probe result into a category of the contract.
	/// </summary>
	/// <param name="errorKind">The exception type name Core reports (<see cref="DeviceProbeResult.ErrorKind"/>), or <see langword="null"/>.</param>
	/// <returns>
	/// <see cref="DeviceFailureKind.ConnectFailed"/> when <paramref name="errorKind"/> is <see langword="null"/> or empty (the same fallback as <see cref="CodeForKind"/>); otherwise the category of the
	/// library exception of that type, and <see cref="DeviceFailureKind.Unknown"/> for a name that is not one of them.
	/// </returns>
	/// <remarks>
	/// A probe result carries the type name and no exception, so the category is read from the type, which is all the library's table looks at for these types. A <see cref="DeviceModeException"/> in a probe is the
	/// privileged-mode step of the driver's session preparation, so it is an authentication failure, exactly as in <see cref="CodeForKind"/>. A refinement that sits on an instance is not visible by type name: a connection guard's lockout refusal is a
	/// <see cref="DeviceAuthenticationException"/> whose kind is <see cref="NetTillerFailureKind.LockoutGuard"/>, so a probe of a locked-out device reports <see cref="DeviceFailureKind.AuthenticationFailed"/>, while a step that holds the exception reads
	/// the kind through <see cref="DataFor"/>.
	/// </remarks>
	public static DeviceFailureKind KindForTypeName(string? errorKind)
	{
		if (string.IsNullOrWhiteSpace(errorKind))
		{
			return DeviceFailureKind.ConnectFailed;
		}

		int separator = errorKind.LastIndexOf('.');
		string typeName = separator >= 0 ? errorKind[(separator + 1)..] : errorKind;

		return typeName switch
		{
			nameof(DeviceAuthenticationException) => DeviceFailureKind.AuthenticationFailed,
			nameof(DeviceHostKeyException) => DeviceFailureKind.HostKeyRejected,
			nameof(DeviceConnectTimeoutException) => DeviceFailureKind.ConnectTimeout,
			nameof(DeviceConnectionException) => DeviceFailureKind.ConnectFailed,
			nameof(DeviceReadTimeoutException) => DeviceFailureKind.ReadTimeout,
			nameof(DeviceReadException) => DeviceFailureKind.ReadFailed,
			nameof(DeviceOutputLimitExceededException) => DeviceFailureKind.OutputLimitExceeded,
			nameof(DevicePromptNotFoundException) => DeviceFailureKind.PromptNotFound,
			nameof(DeviceCommitOutcomeUnknownException) => DeviceFailureKind.CommitOutcomeUnknown,
			nameof(DeviceModeException) => DeviceFailureKind.AuthenticationFailed,
			nameof(DeviceBusyException) => DeviceFailureKind.DeviceBusy,
			nameof(DeviceLeaseStoreException) => DeviceFailureKind.LeaseStoreUnavailable,
			nameof(DeviceAuthorizationException) => DeviceFailureKind.AuthorizationDenied,
			nameof(DeviceProtocolException) => DeviceFailureKind.ProtocolError,
			nameof(DeviceUnsupportedException) => DeviceFailureKind.Unsupported,
			_ => DeviceFailureKind.Unknown,
		};
	}

	/// <summary>
	/// Maps a failure category of the library to the code of the contract.
	/// </summary>
	/// <param name="kind">The library's category.</param>
	/// <returns>The code that the exceptions of that category get from <see cref="CodeFor"/>; <see cref="DeviceErrorCodes.UNKNOWN"/> for a category that this version does not know.</returns>
	/// <remarks>
	/// The arms are written out so that a category the library adds maps to <see cref="DeviceErrorCodes.UNKNOWN"/> until it is added here, and a test that walks every value of the library's enum fails until it is.
	/// </remarks>
	public static string CodeOf(NetTillerFailureKind kind) => kind switch
	{
		NetTillerFailureKind.ConnectFailed => DeviceErrorCodes.CONNECT_FAILED,
		NetTillerFailureKind.ConnectTimeout => DeviceErrorCodes.TIMEOUT,
		NetTillerFailureKind.AuthenticationFailed => DeviceErrorCodes.AUTH_FAILED,
		NetTillerFailureKind.HostKeyRejected => DeviceErrorCodes.HOST_KEY_REJECTED,
		NetTillerFailureKind.ReadFailed => DeviceErrorCodes.READ_FAILED,
		NetTillerFailureKind.ReadTimeout => DeviceErrorCodes.TIMEOUT,
		NetTillerFailureKind.OutputLimitExceeded => DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED,
		NetTillerFailureKind.PromptNotFound => DeviceErrorCodes.PROMPT_NOT_FOUND,
		NetTillerFailureKind.ModeChangeFailed => DeviceErrorCodes.CONFIG_REJECTED,
		NetTillerFailureKind.ConfigRejected => DeviceErrorCodes.CONFIG_REJECTED,
		NetTillerFailureKind.CommitOutcomeUnknown => DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
		NetTillerFailureKind.DeviceBusy => DeviceErrorCodes.DEVICE_BUSY,
		NetTillerFailureKind.Unsupported => DeviceErrorCodes.UNSUPPORTED,
		NetTillerFailureKind.FileTransferFailed => DeviceErrorCodes.TRANSFER_FAILED,
		NetTillerFailureKind.LeaseStoreUnavailable => DeviceErrorCodes.LEASE_STORE_UNAVAILABLE,
		NetTillerFailureKind.LockoutGuard => DeviceErrorCodes.AUTH_FAILED,
		NetTillerFailureKind.AuthorizationDenied => DeviceErrorCodes.AUTHORIZATION_DENIED,
		NetTillerFailureKind.ProtocolError => DeviceErrorCodes.PROTOCOL_ERROR,
		_ => DeviceErrorCodes.UNKNOWN,
	};

	/// <summary>
	/// Asks the classifier about an exception that the mapper does not know by type.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="classifier">The classifiers of failures, or <see langword="null"/> for none.</param>
	/// <returns>The classification, or <see langword="null"/> when there is no classifier, none knows the exception, or the classifier threw: a failure is being reported, and a classifier must not replace it.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure is being reported while the classifier runs: a classifier that throws must not replace it.")]
	private static FailureClassification? ClassificationOf(Exception exception, IFailureClassifier? classifier)
	{
		if (classifier is null)
		{
			return null;
		}

		try
		{
			return classifier.Classify(exception);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}
	}

	/// <summary>
	/// The failure data of a result: what category of failure it was, whether repeating can help, and what it did to the device.
	/// </summary>
	/// <param name="Kind">The category.</param>
	/// <param name="IsRetriable">Whether repeating the operation can succeed.</param>
	/// <param name="Impact">What the failure did to the device, as far as the library knows.</param>
	internal readonly record struct FailureData(DeviceFailureKind Kind, bool IsRetriable, DeviceStateImpact Impact);

	/// <summary>
	/// Determines whether a code describes a transport-level failure, that is, a failure to reach or open a session on the device.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <returns><see langword="true"/> for authentication, host-key, connection, timeout, busy, and prompt failures; otherwise, <see langword="false"/>. A lease store that cannot be reached is not one: the device was never contacted, so it is not known to be down.</returns>
	public static bool IsTransportFailure(string code) => code is
		DeviceErrorCodes.AUTH_FAILED
		or DeviceErrorCodes.HOST_KEY_REJECTED
		or DeviceErrorCodes.CONNECT_FAILED
		or DeviceErrorCodes.TIMEOUT
		or DeviceErrorCodes.DEVICE_BUSY
		or DeviceErrorCodes.PROMPT_NOT_FOUND;

	/// <summary>
	/// Builds the raw diagnostic message for an exception, before scrubbing and bounding.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns>
	/// A single-purpose message: the offending line and matched error for a configuration rejection, a fixed message for a commit that completed
	/// before a later step failed (<see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>), a fixed message for a read that hit the buffer limit
	/// or a regular expression that timed out on a pattern of the driver, otherwise the exception's own message.
	/// </returns>
	/// <remarks>
	/// A confirmed commit and a commit whose outcome is unknown share the code <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> (an orchestration
	/// reconciles both by reading the device back), so the message is what tells them apart. The confirmed case does not depend on the wording of the
	/// Core exception, and never includes device output or the message of the failed step.
	/// </remarks>
	public static string MessageFor(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (exception is DeviceCommitOutcomeUnknownException { CommitConfirmed: true })
		{
			return COMMIT_CONFIRMED_MESSAGE;
		}

		if (exception is DeviceOutputLimitExceededException limit)
		{
			return OutputLimitMessage(limit.Limit);
		}

		// The request's own patterns are converted to a NetTillerRequestException by the activity (with REGEX_TIMEOUT_MESSAGE), so what arrives here timed out
		// on a pattern of the driver or of the prompt.
		if (exception is DeviceReadException { InnerException: RegexMatchTimeoutException } and not DeviceReadTimeoutException)
		{
			return DRIVER_REGEX_TIMEOUT_MESSAGE;
		}

		if (exception is DeviceConfigException { Command: { Length: > 0 } command } config)
		{
			return string.IsNullOrWhiteSpace(config.MatchedError)
				? $"The device rejected the configuration line '{command}'."
				: $"The device rejected the configuration line '{command}': {config.MatchedError}";
		}

		return string.IsNullOrWhiteSpace(exception.Message)
			? exception.GetType().Name
			: exception.Message;
	}

	/// <summary>
	/// Builds the message of a read that hit the buffer limit.
	/// </summary>
	/// <param name="limit">The limit in characters, <see cref="DeviceOutputLimitExceededException.Limit"/>; not positive when the exception does not say.</param>
	/// <returns>A message that names the limit when it is known and never holds device output.</returns>
	internal static string OutputLimitMessage(int limit)
	{
		string amount = limit > 0 ? string.Create(CultureInfo.InvariantCulture, $"more than {limit} characters") : "more characters than the buffer limit allows";
		return $"The device sent {amount} while one read was in progress, so the read was stopped (the limit is NetTillerOptions.MaxBufferedOutputLength). Narrow the command, for example with a filter, or raise the limit; repeating the request cannot help.";
	}
}
