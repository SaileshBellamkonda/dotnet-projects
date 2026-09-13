// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Evaluates the caller-supplied regular expressions of a request (error patterns and guards).
/// </summary>
internal static class NetTillerPatterns
{
	// What Core appends to an expect pattern to remove the command echo from the first line of the reply.
	private const string ECHO_STRIP_SUFFIX = ".*$";

	internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

	/// <summary>
	/// Checks that a request-supplied pattern is a valid regular expression, before any session is opened.
	/// </summary>
	/// <param name="pattern">The regular expression, or <see langword="null"/> or empty for none.</param>
	/// <param name="description">A short name for the pattern used in the failure message, for example <c>error</c>.</param>
	/// <exception cref="NetTillerRequestException">
	/// Thrown when <paramref name="pattern"/> is not a valid regular expression. The message names <paramref name="description"/> and never
	/// quotes the pattern. <see cref="NetTillerFailureMapper"/> maps it to the <c>Unsupported</c> error code, so it is not retried, and the
	/// executor reports it as one Warning line.
	/// </exception>
	/// <remarks>
	/// The pattern is compiled exactly as Core and <see cref="IsMatch"/> compile it (<see cref="RegexOptions.Multiline"/>,
	/// <see cref="RegexOptions.CultureInvariant"/>), so a pattern that passes here does not fail to compile in the session. Compiling parses the
	/// pattern only; it never runs it, so it cannot time out.
	/// </remarks>
	public static void EnsureValid(string? pattern, string description)
	{
		if (string.IsNullOrEmpty(pattern))
		{
			return;
		}

		try
		{
			_ = new Regex(pattern, RegexOptions.Multiline | RegexOptions.CultureInvariant, MatchTimeout);
		}
		catch (ArgumentException)
		{
			throw new NetTillerRequestException($"The {description} pattern is not a valid regular expression.");
		}
	}

	/// <summary>
	/// Determines whether a failure of a Core read is a regular expression that timed out while one of the request's own patterns was evaluated.
	/// </summary>
	/// <param name="exception">The failure that ended the Core call.</param>
	/// <param name="requestPatterns">The patterns the request handed to Core: its expect pattern, its error pattern. <see langword="null"/> and empty entries are skipped.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="exception"/> is a match timeout (a <see cref="DeviceReadException"/> that wraps a
	/// <see cref="RegexMatchTimeoutException"/>, or the exception itself) of a pattern that is one of <paramref name="requestPatterns"/>;
	/// <see langword="false"/> for a timeout of any other pattern (the driver's, the prompt's) and for every other failure.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The origin decides how the failure is classified. A request pattern that is too expensive for the output is a problem of the request that every retry
	/// meets again (<c>Unsupported</c>, and the request is told so). A pattern of the driver or of the prompt that times out is not the request's doing,
	/// and blaming it would send an operator to fix a pattern that is fine.
	/// </para>
	/// <para>
	/// The timeout exception names the pattern that was running (<see cref="RegexMatchTimeoutException.Pattern"/>), so the comparison is exact. Core also runs
	/// an expect pattern with <c>.*$</c> appended, to strip the command echo from the first line of the reply, so that form counts as the request's pattern too.
	/// The exception's input (device output) is never read.
	/// </para>
	/// </remarks>
	public static bool TimedOutOnRequestPattern(Exception exception, params ReadOnlySpan<string?> requestPatterns)
	{
		ArgumentNullException.ThrowIfNull(exception);

		RegexMatchTimeoutException? timeout = exception switch
		{
			DeviceReadTimeoutException => null,
			DeviceReadException { InnerException: RegexMatchTimeoutException inner } => inner,
			RegexMatchTimeoutException raw => raw,
			_ => null,
		};

		if (timeout is null)
		{
			return false;
		}

		foreach (string? pattern in requestPatterns)
		{
			if (!string.IsNullOrEmpty(pattern)
				&& (string.Equals(timeout.Pattern, pattern, StringComparison.Ordinal) || string.Equals(timeout.Pattern, pattern + ECHO_STRIP_SUFFIX, StringComparison.Ordinal)))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Determines whether <paramref name="pattern"/> matches <paramref name="input"/>.
	/// </summary>
	/// <param name="pattern">The regular expression, evaluated with <see cref="RegexOptions.Multiline"/> and <see cref="RegexOptions.CultureInvariant"/> and a match timeout.</param>
	/// <param name="input">The text to search.</param>
	/// <param name="description">A short name for the pattern used in the failure message, for example <c>error</c>.</param>
	/// <param name="timeout">The match timeout. <see langword="null"/> to use <see cref="MatchTimeout"/>.</param>
	/// <returns><see langword="true"/> if the pattern matches; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown with the <c>Unsupported</c> error code when <paramref name="pattern"/> is not a valid regular expression or
	/// takes longer than the match timeout. A pattern that is too expensive for the output would be just as expensive on a
	/// retry, so it is reported as a request problem rather than as a retriable timeout.
	/// </exception>
	public static bool IsMatch(string pattern, string input, string description, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(input);

		try
		{
			return Regex.IsMatch(input, pattern, RegexOptions.Multiline | RegexOptions.CultureInvariant, timeout ?? MatchTimeout);
		}
		catch (ArgumentException)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, $"The {description} pattern is not a valid regular expression.");
		}
		catch (RegexMatchTimeoutException)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, $"The {description} pattern took too long to evaluate against the output.");
		}
	}
}
