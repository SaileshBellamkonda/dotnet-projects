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
public static class NetTillerFailure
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

	/// <summary>
	/// Attempts to read the NetTiller error code from a failure reason.
	/// </summary>
	/// <param name="reason">The failure reason, or <see langword="null"/>.</param>
	/// <param name="code">When this method returns <see langword="true"/>, the recognized code; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="reason"/> contains a <c>[NT:&lt;Code&gt;]</c> prefix whose code is one of <see cref="DeviceErrorCodes"/>; otherwise, <see langword="false"/>.</returns>
	public static bool TryParseReason(string? reason, [NotNullWhen(true)] out string? code)
	{
		code = null;
		if (string.IsNullOrEmpty(reason))
		{
			return false;
		}

		// A plain scan for [NT:<letters>], not a regular expression: this runs in workflow bodies (the retry predicate, the failure readers), where the answer must be the
		// same on every replay, and a match timeout is a wall-clock decision that could differ between two replays of the same reason. The scan is linear in the length of the reason.
		ReadOnlySpan<char> text = reason;
		int searchFrom = 0;
		while (searchFrom < text.Length)
		{
			int prefix = text[searchFrom..].IndexOf(REASON_PREFIX, StringComparison.Ordinal);
			if (prefix < 0)
			{
				return false;
			}

			int codeStart = searchFrom + prefix + REASON_PREFIX.Length;
			int codeEnd = codeStart;
			while (codeEnd < text.Length && char.IsAsciiLetter(text[codeEnd]))
			{
				codeEnd++;
			}

			// The code is one or more ASCII letters closed by ']'; the tokens ([NT:Rollback=RolledBack], [NT:Partial=Yes]) are not codes and are skipped.
			if (codeEnd > codeStart && codeEnd < text.Length && text[codeEnd] == ']')
			{
				string candidate = text[codeStart..codeEnd].ToString();
				if (DeviceErrorCodes.IsKnown(candidate))
				{
					code = candidate;
					return true;
				}
			}

			searchFrom += prefix + 1;
		}

		return false;
	}

	/// <summary>
	/// Attempts to read the NetTiller error code from an exception surfaced by the workflow engine.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes the engine surfaces is accepted.</param>
	/// <param name="code">When this method returns <see langword="true"/>, the recognized code; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if a recognized code was found; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The message, the structured <see cref="FailureDetails"/> of a <see cref="StepFailureException"/>,
	/// <see cref="StepFailedException"/>, or <see cref="SubWorkflowFailedException"/> (including its
	/// <see cref="FailureDetails.InnerFailure"/> chain), aggregate members, and the inner-exception chain are
	/// searched, in that order, to a bounded depth.
	/// </remarks>
	public static bool TryGetCode(Exception? exception, [NotNullWhen(true)] out string? code)
		=> TryGetCodeCore(exception, 0, out code);

	/// <summary>
	/// Reads what is left on the device after the failing step's own rollback, from an exception surfaced by the workflow engine.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes <see cref="TryGetCode"/> accepts is accepted.</param>
	/// <returns>
	/// <see cref="NetTillerRollbackOutcome.RolledBack"/> or <see cref="NetTillerRollbackOutcome.Unknown"/> when a reason carries the corresponding token (see
	/// <see cref="FormatReason(string, string?, NetTillerRollbackOutcome)"/>); otherwise <see cref="NetTillerRollbackOutcome.NotNeeded"/>: the step reported no change on the device, which is also what a
	/// failure before anything was sent looks like.
	/// </returns>
	/// <remarks>
	/// The reasons are searched in the order <see cref="TryGetCode"/> uses; the first one that carries a token decides. When one reason carries several, the most cautious wins, so a reason is never read as a
	/// rollback that is in effect when it also says that the rollback failed. The token of an earlier contract version that reported a successful rollback is not recognized.
	/// </remarks>
	public static NetTillerRollbackOutcome GetRollbackOutcome(Exception? exception)
		=> GetRollbackTokenCore(exception, 0) switch
		{
			RollbackToken.RolledBack => NetTillerRollbackOutcome.RolledBack,
			RollbackToken.Unknown or RollbackToken.Failed => NetTillerRollbackOutcome.Unknown,
			_ => NetTillerRollbackOutcome.NotNeeded,
		};

	/// <summary>
	/// Reads whether the failing step sent rollback lines, from an exception surfaced by the workflow engine.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes <see cref="TryGetCode"/> accepts is accepted.</param>
	/// <returns>
	/// <see langword="true"/> when the reason reports a rollback that is in effect or one that was sent and did not succeed; <see langword="false"/> when none was sent (none requested, none needed, or none possible),
	/// and for a failure that carries no token.
	/// </returns>
	/// <remarks>The workflow reports this as <see cref="ConfigPushResultV2.RollbackAttempted"/>; <see cref="GetRollbackOutcome"/> says what is left on the device.</remarks>
	public static bool IsRollbackAttempted(Exception? exception)
		=> GetRollbackTokenCore(exception, 0) is RollbackToken.RolledBack or RollbackToken.Failed;

	/// <summary>
	/// Reads whether the failing step reported that the device may hold part of the change from an exception surfaced by the workflow engine.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes <see cref="TryGetCode"/> accepts is accepted.</param>
	/// <returns>
	/// <see langword="true"/> when a reason carries the <c>[NT:Partial=Yes]</c> token (see <see cref="FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>);
	/// otherwise <see langword="false"/>, which is also the answer for a failure that predates the token: absence of the token is not a statement that the device is untouched.
	/// </returns>
	/// <remarks>The reasons are searched in the order <see cref="TryGetCode"/> uses; any reason that carries the token decides.</remarks>
	public static bool IsPartiallyApplied(Exception? exception)
		=> HasPartialTokenCore(exception, 0);

	/// <summary>
	/// Determines whether an exception carries a NetTiller code that a retry cannot fix.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> if a recognized code was found and <see cref="IsNonRetriableCode"/> is <see langword="true"/>
	/// for it; <see langword="false"/> for retriable codes, unclassified codes, and exceptions that carry no code.
	/// </returns>
	public static bool IsNonRetriable(Exception? exception)
		=> TryGetCode(exception, out string? code) && IsNonRetriableCode(code);

	/// <summary>
	/// Determines whether a code identifies a failure that a retry cannot fix.
	/// </summary>
	/// <param name="code">The code to classify, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> for <see cref="DeviceErrorCodes.AUTH_FAILED"/>, <see cref="DeviceErrorCodes.HOST_KEY_REJECTED"/>,
	/// <see cref="DeviceErrorCodes.UNSUPPORTED"/>, <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>,
	/// <see cref="DeviceErrorCodes.COMMAND_REJECTED"/>, <see cref="DeviceErrorCodes.TEMPLATE_NOT_FOUND"/>,
	/// <see cref="DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED"/> (the same command floods the same buffer again), <see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/>, <see cref="DeviceErrorCodes.READ_INCOMPLETE"/>, <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/>, <see cref="DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE"/>,
	/// <see cref="DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE"/>, <see cref="DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE"/> and <see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/> (what was sent may have taken effect), and
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> (the change may already be applied, so a workflow must verify the
	/// device state before it sends the change again); otherwise, <see langword="false"/>.
	/// </returns>
	public static bool IsNonRetriableCode(string? code) => code is not null && _nonRetriableCodes.Contains(code);

	/// <summary>Builds the <see cref="FailureDetails"/> a <see cref="StepFailureException"/> carries.</summary>
	/// <remarks>
	/// Never <see cref="FailureDetails(Exception)"/>: that overload records the cause's own message and stack trace
	/// verbatim, which for a device-originated cause could carry secrets the caller has not had a chance to redact.
	/// Only the already-formatted, already-safe reason is recorded, as both <see cref="FailureDetails.ErrorMessage"/>
	/// and (via <see cref="FailureDetails.Properties"/>) the bare code, for a reader that would rather not re-parse it.
	/// </remarks>
	private static FailureDetails BuildDetails(string code, string reason, string? causeTypeName)
		=> new(
			errorType: causeTypeName ?? typeof(NetTillerFailure).FullName ?? nameof(NetTillerFailure),
			errorMessage: reason,
			isNonRetriable: IsNonRetriableCode(code),
			properties: new Dictionary<string, string>(StringComparer.Ordinal) { ["code"] = code });

	/// <summary>Gets the <see cref="FailureDetails"/> of whichever of the three step-failure shapes <paramref name="exception"/> is, if any.</summary>
	private static FailureDetails? GetFailureDetails(Exception exception) => exception switch
	{
		StepFailureException failure => failure.FailureDetails,
		StepFailedException failure => failure.FailureDetails,
		SubWorkflowFailedException failure => failure.FailureDetails,
		_ => null,
	};

	private static bool HasPartialTokenCore(Exception? exception, int depth)
	{
		if (exception is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return false;
		}

		if (HasPartialToken(exception.Message)
			|| (GetFailureDetails(exception) is { } details && HasPartialTokenInFailureDetails(details, 0)))
		{
			return true;
		}

		if (exception is AggregateException aggregate)
		{
			foreach (Exception inner in aggregate.InnerExceptions)
			{
				if (HasPartialTokenCore(inner, depth + 1))
				{
					return true;
				}
			}
		}

		return HasPartialTokenCore(exception.InnerException, depth + 1);
	}

	private static bool HasPartialTokenInFailureDetails(FailureDetails? details, int depth)
		=> details is not null && depth <= MAX_EXCEPTION_DEPTH
			&& (HasPartialToken(details.ErrorMessage) || HasPartialTokenInFailureDetails(details.InnerFailure, depth + 1));

	// The token is fixed text, so a plain search is enough. Finding one that device text forged can only over-report (the steps neutralize a "[NT:" in a message).
	private static bool HasPartialToken(string? reason) => !string.IsNullOrEmpty(reason) && reason.Contains(PARTIAL_TOKEN, StringComparison.Ordinal);

	private static RollbackToken GetRollbackTokenCore(Exception? exception, int depth)
	{
		if (exception is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return RollbackToken.None;
		}

		RollbackToken token = ParseRollback(exception.Message);
		if (token == RollbackToken.None && GetFailureDetails(exception) is { } details)
		{
			token = ParseRollbackFromFailureDetails(details, 0);
		}

		if (token == RollbackToken.None && exception is AggregateException aggregate)
		{
			foreach (Exception inner in aggregate.InnerExceptions)
			{
				token = GetRollbackTokenCore(inner, depth + 1);
				if (token != RollbackToken.None)
				{
					return token;
				}
			}
		}

		return token != RollbackToken.None ? token : GetRollbackTokenCore(exception.InnerException, depth + 1);
	}

	private static RollbackToken ParseRollbackFromFailureDetails(FailureDetails? details, int depth)
	{
		if (details is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return RollbackToken.None;
		}

		RollbackToken token = ParseRollback(details.ErrorMessage);
		return token != RollbackToken.None ? token : ParseRollbackFromFailureDetails(details.InnerFailure, depth + 1);
	}

	// The tokens are fixed text, so a plain search is enough. The most cautious token wins when several appear (failed, then unknown, then rolled back), so a reason is never read as a
	// rollback in effect by mistake (the steps neutralize a "[NT:" that device text would carry into a message).
	private static RollbackToken ParseRollback(string? reason)
	{
		if (string.IsNullOrEmpty(reason))
		{
			return RollbackToken.None;
		}

		if (reason.Contains(ROLLBACK_FAILED_TOKEN, StringComparison.Ordinal))
		{
			return RollbackToken.Failed;
		}

		if (reason.Contains(ROLLBACK_UNKNOWN_TOKEN, StringComparison.Ordinal))
		{
			return RollbackToken.Unknown;
		}

		return reason.Contains(ROLLBACK_ROLLED_BACK_TOKEN, StringComparison.Ordinal) ? RollbackToken.RolledBack : RollbackToken.None;
	}

	// What a reason says about the rollback, before it is folded into the public outcome: Failed and Unknown both read as an unknown device state, but only Failed is an attempt.
	private enum RollbackToken
	{
		None,
		RolledBack,
		Unknown,
		Failed,
	}

	private static bool TryGetCodeCore(Exception? exception, int depth, [NotNullWhen(true)] out string? code)
	{
		code = null;
		if (exception is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return false;
		}

		if (TryParseReason(exception.Message, out code))
		{
			return true;
		}

		if (GetFailureDetails(exception) is { } details && TryGetCodeFromFailureDetails(details, 0, out code))
		{
			return true;
		}

		if (exception is AggregateException aggregate)
		{
			foreach (Exception inner in aggregate.InnerExceptions)
			{
				if (TryGetCodeCore(inner, depth + 1, out code))
				{
					return true;
				}
			}
		}

		return TryGetCodeCore(exception.InnerException, depth + 1, out code);
	}

	private static bool TryGetCodeFromFailureDetails(FailureDetails? details, int depth, [NotNullWhen(true)] out string? code)
	{
		code = null;
		if (details is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return false;
		}

		return TryParseReason(details.ErrorMessage, out code)
			|| TryGetCodeFromFailureDetails(details.InnerFailure, depth + 1, out code);
	}
}
