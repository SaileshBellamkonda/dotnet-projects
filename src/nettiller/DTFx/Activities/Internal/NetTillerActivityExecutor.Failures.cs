// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

internal sealed partial class NetTillerActivityExecutor
{
	/// <summary>
	/// Removes the configured secrets from <paramref name="text"/>.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The scrubbed text; <see langword="null"/> when <paramref name="text"/> is <see langword="null"/>.</returns>
	[return: NotNullIfNotNull(nameof(text))]
	public string? Scrub(string? text) => text is null ? null : Scrubber.Mask(text);

	/// <summary>
	/// Scrubs and bounds a diagnostic message for inclusion in a result or failure.
	/// </summary>
	/// <param name="message">The raw message, or <see langword="null"/>.</param>
	/// <returns>A scrubbed, single-line message of printable text and at most <see cref="MAX_FAILURE_MESSAGE_LENGTH"/> characters.</returns>
	/// <remarks>
	/// <para>
	/// A <c>[NT:</c> in the text is rewritten to <c>[NT.</c>, so text that came from a device cannot pass for the code or a token that the failure
	/// reason carries (see <see cref="NetTillerFailure"/>); the reason's own prefix is added after this call.
	/// </para>
	/// <para>
	/// Every control character is replaced by a space (see <see cref="NetTillerOutputPolicy.Bound"/>): C0 (NUL, BEL, ESC, tab, CR, LF), DEL, C1, and the Unicode
	/// line and paragraph separators. The text is device-derived (a matched error, a rejected line, a parser message), and a message travels into failure
	/// reasons, results, and logs, where an escape or OSC sequence would be interpreted by a terminal or a viewer and a line break would forge a log line.
	/// </para>
	/// </remarks>
	public string SafeMessage(string? message)
		=> NetTillerOutputPolicy.Bound(NetTillerFailure.NeutralizeMarkers(Scrub(message)), MAX_FAILURE_MESSAGE_LENGTH);

	/// <summary>
	/// Classifies an exception into a code and a scrubbed, bounded message.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="classify">An optional operation-specific classifier consulted before the default mapping. It returns <see langword="null"/> to defer.</param>
	/// <returns>The classified failure: the code, the scrubbed message, and the failure data read from the exception (see <see cref="NetTillerFailureMapper.DataFor"/>).</returns>
	public NetTillerFailureInfo Describe(Exception exception, Func<Exception, string?>? classify = null)
	{
		ArgumentNullException.ThrowIfNull(exception);

		string code = classify?.Invoke(exception) ?? NetTillerFailureMapper.CodeFor(exception, _classifier);
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(exception, code, _classifier);
		return new(code, SafeMessage(MaskCall(exception, NetTillerFailureMapper.MessageFor(exception))), data.Kind, data.IsRetriable, data.Impact);
	}

	// A text about a failed call, masked with the secrets of that call, which those of the domain do not include when a credential provider answered with them; the type name when they cannot be read.
	private static string? MaskCall(Exception? cause, string? text) =>
		cause is null || text is null ? text : SecretMasker.MaskForFailure(cause, text) ?? cause.GetType().Name;

	// A task that nobody waits for any more must not leave a failure unobserved: the failure is read, and that is all that is done with it.
	private static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	private void LogFailure(string operation, string? deviceType, DeviceTarget? target, string code, Exception? exception)
	{
		if (_logger is null)
		{
			return;
		}

		string deviceTypeTag = NetTillerActivityTelemetry.NormalizeDeviceType(deviceType);
		string device = target is null ? "unspecified" : $"{target.Host}:{ReportedPort(target)}";
		if ((code is DeviceErrorCodes.UNKNOWN or DeviceErrorCodes.UNKNOWN_AFTER_CHANGE) && exception is not null)
		{
			NetTillerActivityLog.UnclassifiedFailure(_logger, ActivityLogExceptionSanitizer.ForLog(exception, Scrubber), operation, code, deviceTypeTag, device);
		}
		else
		{
			NetTillerActivityLog.ClassifiedFailure(_logger, operation, code, deviceTypeTag, device, exception?.GetType().Name ?? NO_EXCEPTION);
		}
	}

	// The activity abandons the call, so what it did to the device is unknown. A commit that may have been sent is not retriable until the configuration is read back;
	// a plain timeout is retriable (ForCommandsThatMayChange takes that back for commands that may change the device), and its category is the activity's own (the library did not time out, the activity did).
	private static NetTillerFailureInfo TimedOut(TimeSpan limit, bool commitRequested) => commitRequested
		? new(
			DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
			$"The activity exceeded its timeout of {limit} while a commit was requested, so the commit may or may not have been applied. Verify the device configuration before retrying.",
			DeviceFailureKind.CommitOutcomeUnknown,
			IsRetriable: false,
			DeviceStateImpact.Unknown)
		: new(
			DeviceErrorCodes.TIMEOUT,
			$"The activity exceeded its timeout of {limit}.",
			DeviceFailureKind.ActivityTimeout,
			IsRetriable: true,
			DeviceStateImpact.Unknown);

	// A retry policy reads only the code, and neither the limit of this layer nor an unrecognized failure says how much of the commands was sent, so for commands that may change the device a timeout and an unknown failure take
	// the codes that are not repeated. A failure of the library keeps its code where the library calls it retriable or says that the device was not touched.
	private static NetTillerFailureInfo ForCommandsThatMayChange(NetTillerFailureInfo info, Exception failure)
	{
		if (failure is NetTillerException library && (library.IsRetriable || library.DeviceStateImpact == DeviceStateImpact.None))
		{
			return info;
		}

		return info.Code switch
		{
			DeviceErrorCodes.TIMEOUT => info with { Code = DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, IsRetriable = false },
			DeviceErrorCodes.UNKNOWN => info with { Code = DeviceErrorCodes.UNKNOWN_AFTER_CHANGE, IsRetriable = false },
			_ => info,
		};
	}

	/// <summary>
	/// Gets the rule that says what is left on the device after a failure that <see cref="RunAsync"/> raises, for an operation that does not account for it itself.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <returns>
	/// A rule that answers <see cref="NetTillerRollbackOutcome.Unknown"/> when the operation can change the device (<see cref="NetTillerOperations.OperationInfo.ChangesDevice"/>) and the library
	/// did not say that the failure left the device untouched (<see cref="DeviceStateImpact.None"/>), and <see cref="NetTillerRollbackOutcome.NotNeeded"/> otherwise. A failed save or commit therefore
	/// never reads as one that left the device alone unless the library says so; the answer comes from the failure data, never from message text.
	/// </returns>
	public static Func<NetTillerFailureInfo, NetTillerRollbackOutcome> DefaultRollbackFor(string operation)
	{
		bool changesDevice = NetTillerOperations.Find(operation) is { ChangesDevice: true };
		return info => changesDevice && info.Impact != DeviceStateImpact.None ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded;
	}

	/// <summary>
	/// Creates the failure that an activity raises for a classified problem.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <param name="message">The raw message; it is scrubbed and bounded.</param>
	/// <param name="exceptionTypeName">The optional type name of the originating exception, attached as the failure's details.</param>
	/// <returns>A <see cref="DurableTaskFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	public DurableTaskFailureException CreateFailure(string code, string? message, string? exceptionTypeName = null)
		=> NetTillerFailure.Create(code, SafeMessage(message), exceptionTypeName);

	/// <summary>
	/// Creates the failure that an activity raises from inside its operation for a problem that <see cref="RunAsync"/> would not see as an
	/// exception, and reports it in the failure log like every other failed attempt.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type used for the log tag, or <see langword="null"/>.</param>
	/// <param name="target">The device the operation addresses; its host and port are named in the log line.</param>
	/// <param name="code">The error code.</param>
	/// <param name="message">The raw message; it is scrubbed and bounded.</param>
	/// <param name="cause">The exception that led to the failure, or <see langword="null"/> when there is none (a rejection the device reported in a result).</param>
	/// <param name="rollback">Whether the device is back in the state it was in before the change (see <see cref="NetTillerRollbackOutcome"/>); anything but <see cref="NetTillerRollbackOutcome.NotNeeded"/> is written into the reason as a token an orchestration reads.</param>
	/// <param name="rollbackAttempted">Whether rollback lines were sent. With <see cref="NetTillerRollbackOutcome.Unknown"/> it is written as the token for a rollback that was sent and did not succeed.</param>
	/// <param name="partiallyApplied">
	/// Whether the device may hold part of the change: it still holds configuration lines that it accepted and no rollback is confirmed. It is written into the reason as a token an
	/// orchestration reads (see <see cref="NetTillerFailure.IsPartiallyApplied"/>).
	/// </param>
	/// <returns>A <see cref="DurableTaskFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	/// <remarks>
	/// A <see cref="DurableTaskFailureException"/> that an operation raises passes through <see cref="RunAsync"/> unlogged, because it
	/// normally answers a malformed request. A failure of a push that was under way (a rejected line, a lost prompt) is an attempt that failed,
	/// so the operation raises it through this method to get the one Warning line (Error and the exception for <see cref="DeviceErrorCodes.UNKNOWN"/>)
	/// that <see cref="RunAsync"/> writes for every other failed attempt.
	/// </remarks>
	public DurableTaskFailureException CreateLoggedFailure(
		string operation,
		string? deviceType,
		DeviceTarget? target,
		string code,
		string? message,
		Exception? cause = null,
		NetTillerRollbackOutcome rollback = NetTillerRollbackOutcome.NotNeeded,
		bool rollbackAttempted = false,
		bool partiallyApplied = false)
	{
		LogFailure(operation, deviceType, target, code, cause);

		// A device that may hold part of the change is not in the state it was in before: the outcome can be Unknown or RolledBack, never NotNeeded.
		NetTillerRollbackOutcome outcome = partiallyApplied && rollback == NetTillerRollbackOutcome.NotNeeded ? NetTillerRollbackOutcome.Unknown : rollback;
		return NetTillerFailure.Create(code, SafeMessage(MaskCall(cause, message)), outcome, partiallyApplied, rollbackAttempted, cause?.GetType().FullName);
	}

	/// <summary>
	/// Creates the failure that an operation raises when the activity timeout elapsed while it was running, for an operation that has to say
	/// whether the device may hold part of a change, and reports it in the failure log like <see cref="RunAsync"/> does for a timeout.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type used for the log tag, or <see langword="null"/>.</param>
	/// <param name="target">The device the operation addresses; its host and port are named in the log line.</param>
	/// <param name="commitRequested">
	/// <see langword="true"/> when the operation may have sent a commit: the failure is then <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, exactly as
	/// <see cref="RunAsync"/> reports it, and otherwise <see cref="DeviceErrorCodes.TIMEOUT"/>.
	/// </param>
	/// <param name="cause">The cancellation that the elapsed timeout caused.</param>
	/// <param name="partiallyApplied">Whether configuration lines had been accepted, so that the device may hold part of the change (see <see cref="NetTillerFailure.IsPartiallyApplied"/>); the rollback outcome is then <see cref="NetTillerRollbackOutcome.Unknown"/>.</param>
	/// <param name="note">Optional. What else the caller knows (for example that requested rollback commands could not run); it is appended to the message and scrubbed with it.</param>
	/// <param name="timeout">Optional. The timeout the operation ran under. Defaults to <see cref="NetTillerActivityOptions.ActivityTimeout"/>.</param>
	/// <returns>A <see cref="DurableTaskFailureException"/> with the same code and message as the timeout <see cref="RunAsync"/> reports, and the partial token when <paramref name="partiallyApplied"/> is set.</returns>
	/// <remarks>
	/// The timeout of the activity is what cuts a push short, and the exception it leaves is a cancellation, which is not a <see cref="NetTillerException"/> and so
	/// reaches <see cref="RunAsync"/> as a plain timeout that cannot know how many lines were sent. An operation that can read that count raises the timeout through
	/// this method instead, so the failure is not mistaken for one that left the device untouched. No rollback is run past the deadline, so none is claimed: the outcome is
	/// <see cref="NetTillerRollbackOutcome.Unknown"/> when lines were accepted or a commit may have been sent, and <see cref="NetTillerRollbackOutcome.NotNeeded"/> otherwise.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="cause"/> is <see langword="null"/>.</exception>
	public DurableTaskFailureException CreateLoggedTimeoutFailure(
		string operation,
		string? deviceType,
		DeviceTarget? target,
		bool commitRequested,
		OperationCanceledException cause,
		bool partiallyApplied,
		string? note = null,
		TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(cause);

		NetTillerFailureInfo info = TimedOut(timeout ?? Options.ActivityTimeout, commitRequested);
		LogFailure(operation, deviceType, target, info.Code, cause);
		NetTillerRollbackOutcome rollback = partiallyApplied || commitRequested ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded;
		return NetTillerFailure.Create(info.Code, SafeMessage(info.Message + note), rollback, partiallyApplied, cause.GetType().FullName);
	}
}
