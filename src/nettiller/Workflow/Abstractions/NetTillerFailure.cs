// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Provides pure helpers for the <c>[NT:&lt;Code&gt;]</c> failure-reason convention used by NetTiller steps.
/// </summary>
/// <remarks>
/// <para>
/// NetTiller steps raise a <see cref="StepFailureException"/> whose message starts with
/// <c>[NT:&lt;Code&gt;]</c> (see <see cref="DeviceErrorCodes"/>), carrying a <see cref="FailureDetails"/> built from the
/// same reason. When a workflow awaits the step, the engine surfaces that failure as a
/// <see cref="StepFailedException"/>, or as a <see cref="SubWorkflowFailedException"/> one level up when it escapes a
/// child workflow uncaught, each with its own <see cref="FailureDetails"/> reusing the step's. <see cref="TryGetCode"/>
/// tolerates all of these shapes, so workflows can pass any exception they catch, including the one handed to
/// <see cref="WorkflowRunContextExtensions.CreateRetryableClient{T}"/>'s <c>ShouldRetry</c>.
/// </para>
/// <para>
/// The helpers only read text: a code is recognized only when it is one of <see cref="DeviceErrorCodes"/>, and an
/// exception that carries no recognized code is never classified as non-retriable.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// StepRetryPolicy retry = new(TimeSpan.FromSeconds(5), maxAttempts: 3)
/// {
///     ShouldRetry = exception =&gt; !NetTillerFailure.IsNonRetriable(exception),
/// };
/// </code>
/// </example>
/// <seealso cref="DeviceErrorCodes"/>
public static partial class NetTillerFailure
{
	private const string REASON_PREFIX = "[NT:";
	private const string REASON_PREFIX_NEUTRALIZED = "[NT.";
	private const string ROLLBACK_ROLLED_BACK_TOKEN = "[NT:Rollback=RolledBack]";
	private const string ROLLBACK_UNKNOWN_TOKEN = "[NT:Rollback=Unknown]";
	private const string ROLLBACK_FAILED_TOKEN = "[NT:Rollback=Failed]";
	private const string PARTIAL_TOKEN = "[NT:Partial=Yes]";
	private const int MAX_EXCEPTION_DEPTH = 16;

	private static readonly FrozenSet<string> _nonRetriableCodes = FrozenSet.ToFrozenSet(
		[
			DeviceErrorCodes.AUTH_FAILED,
			DeviceErrorCodes.HOST_KEY_REJECTED,
			DeviceErrorCodes.UNSUPPORTED,
			DeviceErrorCodes.CONFIG_REJECTED,
			DeviceErrorCodes.COMMAND_REJECTED,
			DeviceErrorCodes.TEMPLATE_NOT_FOUND,
			DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
			DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED,
			DeviceErrorCodes.PATTERN_TIMEOUT,
			DeviceErrorCodes.READ_INCOMPLETE,
			DeviceErrorCodes.TIMEOUT_AFTER_CHANGE,
			DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE,
			DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE,
			DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE,
			DeviceErrorCodes.UNKNOWN_AFTER_CHANGE,
			DeviceErrorCodes.AUTHORIZATION_DENIED,
			DeviceErrorCodes.PROTOCOL_ERROR,
		],
		StringComparer.Ordinal);

	/// <summary>
	/// Formats a failure reason as <c>[NT:&lt;Code&gt;] message</c>.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>. It must contain only ASCII letters.</param>
	/// <param name="message">The human-readable message, or <see langword="null"/> or empty for a reason that is only the prefix. A <c>[NT:</c> in it is neutralized, see <see cref="NeutralizeMarkers"/>.</param>
	/// <returns>The formatted reason.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <remarks>
	/// The message is passed through <see cref="NeutralizeMarkers"/>, so a caller (a third-party package, or text that a device printed) cannot forge a code or a token (<c>[NT:Rollback=RolledBack]</c>) that the reason states about itself.
	/// </remarks>
	public static string FormatReason(string code, string? message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code);
		if (!code.All(char.IsAsciiLetter))
		{
			throw new ArgumentException("The code must contain only ASCII letters.", nameof(code));
		}

		return string.IsNullOrEmpty(message)
			? $"{REASON_PREFIX}{code}]"
			: $"{REASON_PREFIX}{code}] {NeutralizeMarkers(message)}";
	}

	/// <summary>
	/// Replaces every <c>[NT:</c> in a text with <c>[NT.</c>, so the text cannot pass for a code or a token of the failure-reason convention.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns><paramref name="text"/> with each <c>[NT:</c> replaced; <see langword="null"/> when <paramref name="text"/> is <see langword="null"/>.</returns>
	/// <remarks>
	/// <see cref="FormatReason(string, string?)"/> applies this to its message, so a message that goes into a reason needs no call of its own; the activity and step executors apply it to every message they hand out, results included, which do not pass through a reason.
	/// The replacement is idempotent.
	/// </remarks>
	[return: NotNullIfNotNull(nameof(text))]
	public static string? NeutralizeMarkers(string? text)
		=> text?.Replace(REASON_PREFIX, REASON_PREFIX_NEUTRALIZED, StringComparison.Ordinal);

	/// <summary>
	/// Creates a <see cref="StepFailureException"/> whose message is formatted with <see cref="FormatReason(string, string?)"/>.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>.</param>
	/// <param name="message">The human-readable message.</param>
	/// <param name="causeTypeName">
	/// The full type name of the underlying cause, recorded as the <see cref="FailureDetails.ErrorType"/> that flows to the
	/// parent workflow alongside the reason. <see langword="null"/> uses this type's own name, for a failure with no
	/// specific underlying exception (a request-validation failure, for example).
	/// </param>
	/// <returns>The failure, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	public static StepFailureException Create(string code, string? message, string? causeTypeName = null)
	{
		string reason = FormatReason(code, message);
		return new StepFailureException(reason, BuildDetails(code, reason, causeTypeName));
	}

	/// <summary>
	/// Formats a failure reason that also reports the outcome of the rollback the failing step ran in its own session.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>. It must contain only ASCII letters.</param>
	/// <param name="message">The human-readable message, or <see langword="null"/> or empty for a reason that has no message.</param>
	/// <param name="rollback">
	/// What is left on the device. <see cref="NetTillerRollbackOutcome.NotNeeded"/> yields exactly the reason of <see cref="FormatReason(string, string?)"/>; <see cref="NetTillerRollbackOutcome.RolledBack"/> adds a
	/// <c>[NT:Rollback=RolledBack]</c> token and <see cref="NetTillerRollbackOutcome.Unknown"/> a <c>[NT:Rollback=Unknown]</c> token right after the code, so a bound that cuts a long message cannot cut the token off.
	/// </param>
	/// <returns>The formatted reason.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rollback"/> is not a defined value.</exception>
	/// <remarks>The token has the shape of a code (<c>[NT:...]</c>) but is not one: <see cref="TryParseReason"/> skips it and still finds the code, so a reader that predates the token is unaffected.</remarks>
	public static string FormatReason(string code, string? message, NetTillerRollbackOutcome rollback)
		=> FormatReason(code, message, rollback, partiallyApplied: false, rollbackAttempted: false);

	/// <summary>
	/// Formats a failure reason that reports the outcome of the in-session rollback and whether the device may hold part of the change.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>. It must contain only ASCII letters.</param>
	/// <param name="message">The human-readable message, or <see langword="null"/> or empty for a reason that has no message.</param>
	/// <param name="rollback">What is left on the device; see <see cref="FormatReason(string, string?, NetTillerRollbackOutcome)"/>.</param>
	/// <param name="partiallyApplied">
	/// <see langword="true"/> when the step had sent configuration lines that the device accepted and still holds (a candidate that was discarded after the rejection, or a FortiOS block
	/// that was aborted, holds none) and no rollback is confirmed, so the device may hold part of the change. It adds a <c>[NT:Partial=Yes]</c> token after the rollback token, which <see cref="IsPartiallyApplied"/> reads back.
	/// </param>
	/// <param name="rollbackAttempted">
	/// <see langword="true"/> when rollback lines were sent and the outcome is <see cref="NetTillerRollbackOutcome.Unknown"/> (they were rejected, the read failed, or the step timeout cut them off): the token is then
	/// <c>[NT:Rollback=Failed]</c>, which <see cref="GetRollbackOutcome"/> reads as <see cref="NetTillerRollbackOutcome.Unknown"/> and <see cref="IsRollbackAttempted"/> as an attempt. It has no effect on the other outcomes
	/// (a rollback that is in effect is an attempt by definition, and nothing is attempted when nothing needs undoing).
	/// </param>
	/// <returns>The formatted reason. With <see cref="NetTillerRollbackOutcome.NotNeeded"/> and <paramref name="partiallyApplied"/> <see langword="false"/> it is exactly the reason of <see cref="FormatReason(string, string?)"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rollback"/> is not a defined value.</exception>
	/// <remarks>
	/// The tokens have the shape of a code (<c>[NT:...]</c>) but are not codes: <see cref="TryParseReason"/> skips them and still finds the code, so a reader that
	/// predates them is unaffected. They follow the <c>[NT:Code]</c> prefix and precede the message, so a bound that cuts a long message cannot cut them off.
	/// </remarks>
	public static string FormatReason(string code, string? message, NetTillerRollbackOutcome rollback, bool partiallyApplied, bool rollbackAttempted = false)
	{
		string reason = FormatReason(code, message);
		string? rollbackToken = rollback switch
		{
			NetTillerRollbackOutcome.NotNeeded => null,
			NetTillerRollbackOutcome.RolledBack => ROLLBACK_ROLLED_BACK_TOKEN,
			NetTillerRollbackOutcome.Unknown => rollbackAttempted ? ROLLBACK_FAILED_TOKEN : ROLLBACK_UNKNOWN_TOKEN,
			_ => throw new ArgumentOutOfRangeException(nameof(rollback), rollback, "The rollback outcome is not defined."),
		};

		if (rollbackToken is null && !partiallyApplied)
		{
			return reason;
		}

		// The tokens follow the "[NT:Code]" prefix, before the message.
		int prefixLength = REASON_PREFIX.Length + code.Length + 1;
		string tokens = (rollbackToken is null ? string.Empty : $" {rollbackToken}") + (partiallyApplied ? $" {PARTIAL_TOKEN}" : string.Empty);
		return $"{reason[..prefixLength]}{tokens}{reason[prefixLength..]}";
	}

	/// <summary>
	/// Creates a <see cref="StepFailureException"/> whose message is formatted with
	/// <see cref="FormatReason(string, string?, NetTillerRollbackOutcome)"/>.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>.</param>
	/// <param name="message">The human-readable message.</param>
	/// <param name="rollback">What is left on the device after the failing step's own rollback.</param>
	/// <param name="causeTypeName">The underlying cause's full type name; see <see cref="Create(string, string?, string?)"/>.</param>
	/// <returns>The failure, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rollback"/> is not a defined value.</exception>
	public static StepFailureException Create(string code, string? message, NetTillerRollbackOutcome rollback, string? causeTypeName = null)
		=> Create(code, message, rollback, partiallyApplied: false, rollbackAttempted: false, causeTypeName);

	/// <summary>
	/// Creates a <see cref="StepFailureException"/> whose message is formatted with
	/// <see cref="FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>.</param>
	/// <param name="message">The human-readable message.</param>
	/// <param name="rollback">What is left on the device after the failing step's own rollback.</param>
	/// <param name="partiallyApplied">Whether the device may hold part of the change; see <see cref="FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>.</param>
	/// <param name="causeTypeName">The underlying cause's full type name; see <see cref="Create(string, string?, string?)"/>.</param>
	/// <returns>The failure, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rollback"/> is not a defined value.</exception>
	public static StepFailureException Create(string code, string? message, NetTillerRollbackOutcome rollback, bool partiallyApplied, string? causeTypeName = null)
		=> Create(code, message, rollback, partiallyApplied, rollbackAttempted: false, causeTypeName);

	/// <summary>
	/// Creates a <see cref="StepFailureException"/> whose message also says whether rollback lines were sent.
	/// </summary>
	/// <param name="code">The error code, normally one of <see cref="DeviceErrorCodes"/>.</param>
	/// <param name="message">The human-readable message.</param>
	/// <param name="rollback">What is left on the device after the failing step's own rollback.</param>
	/// <param name="partiallyApplied">Whether the device may hold part of the change; see <see cref="FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>.</param>
	/// <param name="rollbackAttempted">Whether rollback lines were sent and did not succeed; see <see cref="FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>.</param>
	/// <param name="causeTypeName">The underlying cause's full type name; see <see cref="Create(string, string?, string?)"/>.</param>
	/// <returns>The failure, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, or contains characters other than ASCII letters.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rollback"/> is not a defined value.</exception>
	public static StepFailureException Create(string code, string? message, NetTillerRollbackOutcome rollback, bool partiallyApplied, bool rollbackAttempted, string? causeTypeName = null)
	{
		string reason = FormatReason(code, message, rollback, partiallyApplied, rollbackAttempted);
		return new StepFailureException(reason, BuildDetails(code, reason, causeTypeName));
	}
}
