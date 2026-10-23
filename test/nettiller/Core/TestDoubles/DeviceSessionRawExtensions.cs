// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The primitives of the channel that the engine itself does not use: each is a few lines over the read engine of a session. Only tests drive a session through them, so they live here, over the internal
/// accessors of <see cref="DeviceSession"/>, and the behaviour they define (what a read keeps for the next one, how it times out, what an exception carries) stays pinned by the tests that use them.
/// </summary>
internal static class DeviceSessionRawExtensions
{
	private static readonly TimeSpan _defaultQuietPeriod = TimeSpan.FromSeconds(2);

	/// <summary>The quiet window a buffer clear starts with, which is also every window when the clear does not back off.</summary>
	private static readonly TimeSpan _clearOpeningQuiet = TimeSpan.FromMilliseconds(20);

	/// <summary>What a batch of text adds to the next quiet window of a buffer clear that backs off.</summary>
	private static readonly TimeSpan _clearQuietStep = TimeSpan.FromMilliseconds(150);

	/// <summary>The longest quiet window of a buffer clear that backs off, when the caller names none: two round trips of a satellite link, so a pause between the bursts of a late banner fits inside one window.</summary>
	private static readonly TimeSpan _clearDefaultLongestWait = TimeSpan.FromMilliseconds(1200);

	/// <summary>The time a buffer clear may spend in all, after which it starts no further quiet window: the windows take about 4.4 seconds to grow to the default longest one, and the rest pays for three of them.</summary>
	private static readonly TimeSpan _clearBudget = TimeSpan.FromSeconds(8);

	/// <summary>The shortest quiet window the engine is asked to watch for.</summary>
	private static readonly TimeSpan _smallestQuiet = TimeSpan.FromMilliseconds(1);

	/// <summary>Reads until a pattern matches, and keeps what follows the match for the next read.</summary>
	/// <param name="session">The session.</param>
	/// <param name="pattern">The pattern.</param>
	/// <param name="readTimeout">The time to wait, or <see langword="null"/> for the connection's read timeout; zero waits without a limit.</param>
	/// <param name="options">The options of the pattern.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The text up to and including the match.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="readTimeout"/> is negative.</exception>
	/// <exception cref="DeviceReadTimeoutException">Thrown when the pattern did not match in time; the message does not quote the pattern, and the partial output is shortened and scrubbed.</exception>
	internal static async Task<string> ReadUntilPatternAsync(this DeviceSession session, string pattern, TimeSpan? readTimeout = null, RegexOptions options = RegexOptions.None, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(pattern);
		session.ThrowIfDisposed();
		ThrowIfNegative(readTimeout, nameof(readTimeout));

		TimeSpan timeout = session.Context.ResolveTimeout(readTimeout ?? session.Options.ReadTimeout);
		ReadResult result = await session.Context.ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = pattern, Options = options, Role = ReadPatternRole.Expect }],
				Timeout = timeout,
				MaxLength = session.Context.Limit,
			},
			cancellationToken).ConfigureAwait(false);

		return Complete(session, result, timeout, message: null);
	}

	/// <summary>Reads until the device has been quiet for a time.</summary>
	/// <param name="session">The session.</param>
	/// <param name="lastRead">The quiet period, or <see langword="null"/> for two seconds.</param>
	/// <param name="readTimeout">The most time to read, or <see langword="null"/> for two minutes; zero removes the limit on the total time.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>Everything the device sent.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="lastRead"/> or <paramref name="readTimeout"/> is negative.</exception>
	/// <exception cref="DeviceReadTimeoutException">Thrown when the device sent nothing, or never went quiet, within the time.</exception>
	internal static async Task<string> ReadChannelTimingAsync(this DeviceSession session, TimeSpan? lastRead = null, TimeSpan? readTimeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		session.ThrowIfDisposed();
		ThrowIfNegative(readTimeout, nameof(readTimeout));

		TimeSpan quiet = lastRead ?? _defaultQuietPeriod;
		ArgumentOutOfRangeException.ThrowIfLessThan(quiet, TimeSpan.Zero, nameof(lastRead));
		TimeSpan timeout = session.Context.ResolveTimeout(readTimeout ?? DeviceSession.DefaultTimingReadTimeout);
		ReadResult result = await session.Context.ReadAsync(
			new ReadSpec
			{
				Mode = ReadMode.Quiet,
				Settle = quiet > TimeSpan.Zero ? quiet : TimeSpan.FromMilliseconds(1),
				Timeout = timeout,
				MaxLength = session.Context.Limit,
			},
			cancellationToken).ConfigureAwait(false);

		return Complete(
			session,
			result,
			timeout,
			DeviceSession.QuietEndTimeoutMessage(timeout, "the readTimeout parameter"));
	}

	/// <summary>Waits for a time, collecting what arrives so that the next read returns it.</summary>
	/// <param name="session">The session.</param>
	/// <param name="duration">How long to wait.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the time is over.</returns>
	internal static Task PauseAsync(this DeviceSession session, TimeSpan duration, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		session.ThrowIfDisposed();

		return session.Context.Engine.PauseAsync(duration, session.Context.Limit, cancellationToken).AsTask();
	}

	/// <summary>Throws away everything that is waiting on the channel or kept by the session, and returns it, once the channel has had a quiet window with nothing in it.</summary>
	/// <param name="session">The session.</param>
	/// <param name="backoff">Whether each batch of text that turns up lengthens the next quiet window; when <see langword="false"/> every window is as short as the first.</param>
	/// <param name="longestWait">The longest quiet window, or <see langword="null"/> for 1.2 seconds; it does not matter when <paramref name="backoff"/> is <see langword="false"/>.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>What was thrown away, with the terminal control sequences removed.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when what the device sends outgrows the output limit before the channel falls quiet.</exception>
	/// <remarks>
	/// <para>
	/// The session forgets its current prompt first, because what is discarded may hold the text that shows where it is. The routine then keeps taking quiet windows, each one a quiet-mode read of the engine, until the
	/// device has been quiet for a whole window or the time budget is used up. The first window lasts 20 ms. With <paramref name="backoff"/>, a window that brought text is followed by one 150 ms longer, up to
	/// <paramref name="longestWait"/>; without it every window stays at 20 ms.
	/// </para>
	/// <para>
	/// The default for <paramref name="longestWait"/> is 1.2 seconds. The design assumption is a slow link, a satellite hop with a round trip of about 600 ms for example, over which a banner or a message of the day may arrive
	/// in two bursts with a pause of about one round trip between them. A window of two round trips spans that pause, so the second burst is discarded with the first and not left to be read as the reply to the next command.
	/// </para>
	/// <para>
	/// Each window that brought text is 150 ms longer than the one before, so the windows reach 1.2 seconds at the ninth, about 4.4 seconds after the call began, when the first eight have used their time. No window starts once
	/// eight seconds have passed since the call began, and a window is cut short to fit in what is left of them; that is room for three windows of the longest length after the growth. A device that never stops printing therefore
	/// holds the routine for about eight seconds, more only by the extra time the engine may add to the reads in progress when chunks end in a carriage return. A device that prints without a pause reaches the output limit
	/// long before.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static async Task<string> ClearBufferAsync(this DeviceSession session, bool backoff = true, TimeSpan? longestWait = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		session.ThrowIfDisposed();

		// With no backoff the longest window is the opening one, so the wait never grows and a single code path serves both modes.
		TimeSpan cap = backoff ? longestWait ?? _clearDefaultLongestWait : _clearOpeningQuiet;
		TimeSpan nextWait = ClampWait(_clearOpeningQuiet, cap);
		TimeProvider clock = session.Context.TimeProvider;
		long startedAt = clock.GetTimestamp();
		StringBuilder? thrownAway = null;

		session.Context.ForgetPrompt();
		TimeSpan budgetLeft = _clearBudget;
		while (budgetLeft > TimeSpan.Zero)
		{
			string arrived = await WatchQuietWindowAsync(session, Min(nextWait, budgetLeft), cancellationToken).ConfigureAwait(false);
			if (arrived.Length == 0)
			{
				// A whole window passed with nothing in it: the device has been quiet.
				break;
			}

			thrownAway ??= new StringBuilder();
			thrownAway.Append(arrived);
			DeviceSession.EnsureWithinBufferedOutputLimit(thrownAway.Length, session.Context.Limit);
			nextWait = ClampWait(nextWait + _clearQuietStep, cap);
			budgetLeft = _clearBudget - clock.GetElapsedTime(startedAt);
		}

		return thrownAway is null ? string.Empty : TerminalText.RemoveEscapeSequences(thrownAway.ToString(), session.Context.EnterSequence, session.Context.Limit);
	}

	/// <summary>Reads up to the echo of a command that was written.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command, without its terminator.</param>
	/// <param name="readTimeout">How long to wait for the echo.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The text up to the echo.</returns>
	/// <exception cref="DeviceReadTimeoutException">Thrown when the echo did not arrive in time; neither the message nor the exception chain carries the command.</exception>
	internal static async Task<string> CommandEchoReadAsync(this DeviceSession session, string command, TimeSpan readTimeout, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrEmpty(command);
		session.ThrowIfDisposed();

		return await session.ReadCommandEchoAsync(command, session.Context.ResolveTimeout(readTimeout), session.Context.Limit, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets whether the connection has an enable secret.</summary>
	/// <param name="session">The session.</param>
	/// <returns><see langword="true"/> when a non-empty enable secret was supplied; the secret itself is never exposed.</returns>
	internal static bool HasSecret(this DeviceSession session)
	{
		ArgumentNullException.ThrowIfNull(session);

		return session.Context.Has(DriverSecret.PrivilegedModeSecret);
	}

	/// <summary>Types the login password, followed by a line end.</summary>
	/// <param name="session">The session.</param>
	/// <param name="terminator">What ends the line, or <see langword="null"/> for the Enter key of the device type.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the password was written.</returns>
	/// <exception cref="DeviceAuthenticationException">Thrown when the connection has no password: nothing is written, because an empty answer to a password prompt can lock an account.</exception>
	/// <remarks>The password is written exactly as it was configured, without trimming it. It never reaches a log, and no exception carries it.</remarks>
	internal static async Task WritePasswordAsync(this DeviceSession session, string? terminator = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		session.ThrowIfDisposed();

		await session.Context.WriteSecretAsync(DriverSecret.Password, terminator ?? session.Context.EnterSequence, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Types the enable secret, followed by a line end.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the secret was written.</returns>
	/// <exception cref="DeviceAuthenticationException">Thrown when the connection has no enable secret: nothing is written.</exception>
	/// <remarks>The secret is written without its trailing white space. It never reaches a log; a transcript that records writes shows the mask.</remarks>
	internal static async Task WriteSecretAsync(this DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		session.ThrowIfDisposed();

		await session.Context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, session.Context.EnterSequence, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Brings a quiet window into the range the engine can watch: no longer than the longest wait, and no shorter than a millisecond.</summary>
	/// <param name="wanted">The window.</param>
	/// <param name="longest">The longest window; zero or less leaves the smallest one.</param>
	/// <returns>The window, never shorter than a millisecond.</returns>
	private static TimeSpan ClampWait(TimeSpan wanted, TimeSpan longest)
	{
		TimeSpan clamped = Min(wanted, longest);
		return clamped > _smallestQuiet ? clamped : _smallestQuiet;
	}

	/// <summary>Watches the channel for one quiet window and returns whatever arrived during it, or was already waiting when it began.</summary>
	/// <param name="session">The session.</param>
	/// <param name="quiet">The length of the window; positive.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The text, empty when the channel and the engine held nothing.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when the text reached the output limit.</exception>
	/// <remarks>The read goes to the engine rather than the context: a window that ends without a whole quiet period is the normal end of a clear, not a failed read of the session.</remarks>
	private static async ValueTask<string> WatchQuietWindowAsync(DeviceSession session, TimeSpan quiet, CancellationToken cancellationToken)
	{
		ReadResult read = await session.Context.Engine.ReadAsync(
			new ReadSpec
			{
				Mode = ReadMode.Quiet,
				Settle = quiet,
				Timeout = quiet,
				MaxLength = session.Context.Limit,
			},
			cancellationToken).ConfigureAwait(false);

		if (read.Truncated)
		{
			throw session.Context.LimitExceeded();
		}

		// A window that ran out of time leaves what arrived in the engine; one that saw its whole quiet period through has handed the text over already.
		return read.TimedOut
			? await session.Context.Engine.ReadAvailableAsync(session.Context.Limit, cancellationToken).ConfigureAwait(false)
			: read.Text;
	}

	private static void ThrowIfNegative(TimeSpan? time, string paramName)
	{
		if (time is { } value)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, paramName);
		}
	}

	/// <summary>Removes the terminal control sequences the platform has the engine remove from everything the device prints.</summary>
	/// <param name="session">The session.</param>
	/// <param name="text">The text.</param>
	/// <returns>The text without the matches of the expression of the platform and without escape sequences.</returns>
	internal static string RemoveEscapeSequences(this DeviceSession session, string text)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(text);

		return session.Context.Engine.RemoveControlSequences(text, session.Context.Limit);
	}

	/// <summary>Replaces the character sequences that end a line, as the engine does with everything the device prints.</summary>
	/// <param name="session">The session.</param>
	/// <param name="text">The text.</param>
	/// <returns>The text with one line separator for every line end of the platform.</returns>
	internal static string ReplaceLineEnds(this DeviceSession session, string text)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(text);

		return TerminalText.ReplaceLineEnds(text, session.Context.OutputNewLine, session.Context.Engine.LineEndExpression);
	}

	private static string Complete(DeviceSession session, ReadResult result, TimeSpan timeout, string? message)
	{
		if (result.Truncated)
		{
			throw session.Context.LimitExceeded();
		}

		if (result.TimedOut)
		{
			throw session.Context.TimeoutOf(result.Text, timeout, message);
		}

		return result.Text;
	}

	private static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;
}
