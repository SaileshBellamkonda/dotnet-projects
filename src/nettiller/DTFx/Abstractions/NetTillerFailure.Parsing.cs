// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.NetTiller.DTFx;

public static partial class NetTillerFailure
{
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

		// A plain scan for [NT:<letters>], not a regular expression: this runs in orchestration bodies (the retry predicate, the failure readers), where the answer must be the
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
	/// Attempts to read the NetTiller error code from an exception surfaced by DTFx.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes DTFx surfaces is accepted.</param>
	/// <param name="code">When this method returns <see langword="true"/>, the recognized code; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if a recognized code was found; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The message, the <see cref="TaskFailureException.Details"/>, the structured
	/// <see cref="OrchestrationException.FailureDetails"/> (including its inner failures), aggregate members, and the
	/// inner-exception chain are searched, in that order, to a bounded depth.
	/// </remarks>
	public static bool TryGetCode(Exception? exception, [NotNullWhen(true)] out string? code)
		=> TryGetCodeCore(exception, 0, out code);

	/// <summary>
	/// Reads what is left on the device after the failing activity's own rollback, from an exception surfaced by DTFx.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes <see cref="TryGetCode"/> accepts is accepted.</param>
	/// <returns>
	/// <see cref="NetTillerRollbackOutcome.RolledBack"/> or <see cref="NetTillerRollbackOutcome.Unknown"/> when a reason carries the corresponding token (see
	/// <see cref="FormatReason(string, string?, NetTillerRollbackOutcome)"/>); otherwise <see cref="NetTillerRollbackOutcome.NotNeeded"/>: the activity reported no change on the device, which is also what a
	/// failure before anything was sent looks like.
	/// </returns>
	/// <remarks>
	/// The reasons are searched in the order <see cref="TryGetCode"/> uses; the first one that carries a token decides. When one reason carries several, the most cautious wins, so a reason is never read as a
	/// rollback that is in effect when it also says that the rollback failed.
	/// </remarks>
	public static NetTillerRollbackOutcome GetRollbackOutcome(Exception? exception)
		=> GetRollbackTokenCore(exception, 0) switch
		{
			RollbackToken.RolledBack => NetTillerRollbackOutcome.RolledBack,
			RollbackToken.Unknown or RollbackToken.Failed => NetTillerRollbackOutcome.Unknown,
			_ => NetTillerRollbackOutcome.NotNeeded,
		};

	/// <summary>
	/// Reads whether the failing activity sent rollback lines, from an exception surfaced by DTFx.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>. Any of the shapes <see cref="TryGetCode"/> accepts is accepted.</param>
	/// <returns>
	/// <see langword="true"/> when the reason reports a rollback that is in effect or one that was sent and did not succeed; <see langword="false"/> when none was sent (none requested, none needed, or none possible),
	/// and for a failure that carries no token.
	/// </returns>
	/// <remarks>The orchestration reports this as <see cref="ConfigPushResultV2.RollbackAttempted"/>; <see cref="GetRollbackOutcome"/> says what is left on the device.</remarks>
	public static bool IsRollbackAttempted(Exception? exception)
		=> GetRollbackTokenCore(exception, 0) is RollbackToken.RolledBack or RollbackToken.Failed;

	/// <summary>
	/// Reads whether the failing activity reported that the device may hold part of the change from an exception surfaced by DTFx.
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
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> (the change may already be applied, so an orchestration must verify the
	/// device state before it sends the change again); otherwise, <see langword="false"/>.
	/// </returns>
	public static bool IsNonRetriableCode(string? code) => code is not null && _nonRetriableCodes.Contains(code);

	private static bool HasPartialTokenCore(Exception? exception, int depth)
	{
		if (exception is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return false;
		}

		if (HasPartialToken(exception.Message)
			|| (exception is TaskFailureException failure && HasPartialToken(failure.Details))
			|| (exception is OrchestrationException { FailureDetails: { } details } && HasPartialTokenInFailureDetails(details, 0)))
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

	// The token is fixed text, so a plain search is enough. Finding one that device text forged can only over-report (the activities neutralize a "[NT:" in a message).
	private static bool HasPartialToken(string? reason) => !string.IsNullOrEmpty(reason) && reason.Contains(PARTIAL_TOKEN, StringComparison.Ordinal);

	private static RollbackToken GetRollbackTokenCore(Exception? exception, int depth)
	{
		if (exception is null || depth > MAX_EXCEPTION_DEPTH)
		{
			return RollbackToken.None;
		}

		RollbackToken token = ParseRollback(exception.Message);
		if (token == RollbackToken.None && exception is TaskFailureException failure)
		{
			token = ParseRollback(failure.Details);
		}

		if (token == RollbackToken.None && exception is OrchestrationException { FailureDetails: { } details })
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
	// rollback in effect by mistake (the activities neutralize a "[NT:" that device text would carry into a message).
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

		if (exception is TaskFailureException failure && TryParseReason(failure.Details, out code))
		{
			return true;
		}

		if (exception is OrchestrationException { FailureDetails: { } details } && TryGetCodeFromFailureDetails(details, 0, out code))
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
