// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A declarative, immutable description of the faults that <see cref="TransportDecoratorBuilderExtensions.AddFaultInjection"/> puts into the conversation between a session and a device: a connection that drops in the middle of a commit, a device that answers late, a flood of
/// garbage or of escape sequences, a prompt that arrives in pieces, and a password that has expired.
/// </summary>
/// <remarks>
/// <para>
/// <b>Built by chaining.</b> <see cref="Empty"/> is the description of a healthy device. Every method returns a new description that holds the faults of the one it was called on plus one more; no description ever changes, so one can be shared by many hosts and tests, and a description that was
/// derived from another leaves it as it was.
/// </para>
/// <para>
/// <b>Which write a fault belongs to.</b> Each fault but <see cref="ExpirePassword()"/> belongs to one line that the session writes: the line is compared as it was written, without its line ending, character for character (ordinal), so the line of a commit is the whole commit line
/// of the platform, <c>commit</c> and <c>commit confirmed 5</c> being two lines. The faults apply to every connection of the credential domain and to every write of that line. When several faults belong to one line the first one that was added applies and the others are never
/// reached; this package knows no command language, so the caller names the exact line of the platform it is testing.
/// </para>
/// <para>
/// <b>What a fault does to the answer.</b> The answer to a write is the text that the wrapped transport has made readable when the write returns, which is every answer of the transports of this package. A fault changes that answer or what follows it: <see cref="DropBefore"/> never sends the
/// line, <see cref="DropAfter"/> sends it and withholds the answer, <see cref="Delay"/> holds the answer back on the manual clock, <see cref="FloodGarbage"/> and <see cref="FloodAnsi"/> replace it, and <see cref="SplitPrompt"/> cuts the end of it off and delivers that later. The device itself is
/// untouched: it received the line (except after <see cref="DropBefore"/>) and changed its state as it always does, which is what makes the outcome of a commit unknown to the session while a test can still read it from the device.
/// </para>
/// <para>
/// <b>Time.</b> Every delay runs on the <see cref="ManualTimeProvider"/> of the host. Nothing sleeps and no timer is armed: a wait that falls in a delay advances the manual clock to the moment the text is released, or by its whole timeout when the text comes later than that.
/// A delay and a gap are longer than zero and at most 365 days, so that the moment of release cannot overflow the clock; a longer time is refused when the fault is added, not cut short.
/// </para>
/// <para>
/// <b>What a fault can reach.</b> The faults act on the text that the wrapped transport has made readable when a write returns, which is every answer of the transports of this package. A carrier that makes its answer readable later gets no <see cref="Delay"/>, <see cref="SplitPrompt"/> or flood for that
/// text: it passes through unchanged. A drop before or after a write, and the expired password, do not depend on when the answer arrives.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// FaultPlan faults = FaultPlan.Empty.DropAfter("commit").Delay("show version", TimeSpan.FromSeconds(3));
/// services.AddNetTiller("NetTiller")
///     .UseFakeDeviceProtocol()
///     .ConfigureDecorators(decorators => decorators.AddFaultInjection(faults));
/// </code>
/// </example>
public sealed class FaultPlan
{
	/// <summary>The kinds of fault that a description can hold.</summary>
	internal enum FaultKind
	{
		/// <summary>The connection drops before the line is sent.</summary>
		DropBefore,

		/// <summary>The connection drops after the line is sent, before any of the answer is read.</summary>
		DropAfter,

		/// <summary>The answer is released later on the manual clock.</summary>
		Delay,

		/// <summary>The answer is replaced by lines of garbage.</summary>
		FloodGarbage,

		/// <summary>The answer is replaced by escape sequences.</summary>
		FloodAnsi,

		/// <summary>The end of the answer is released later than the rest.</summary>
		SplitPrompt,
	}

	/// <summary>One fault that belongs to one written line.</summary>
	/// <param name="Kind">What the fault does.</param>
	/// <param name="Line">The line that triggers it, without a line ending.</param>
	/// <param name="Time">The delay of <see cref="FaultKind.Delay"/>, or the gap of <see cref="FaultKind.SplitPrompt"/>; zero for every other kind.</param>
	/// <param name="Size">The number of characters of a flood, or the number of characters that <see cref="FaultKind.SplitPrompt"/> cuts off the end; zero for every other kind.</param>
	internal readonly record struct Rule(FaultKind Kind, string Line, TimeSpan Time, int Size);

	/// <summary>The line of noise that a garbage flood is made of: printable text that holds no prompt terminator and nothing that a device asks for.</summary>
	internal const string GARBAGE_LINE = "q7!Zr@k2&w9^m\r\n";

	/// <summary>The escape sequence that an escape flood is made of: an insert-line sequence, which a terminal expands to the number of lines it names (64 here; the engine expands at most 1000 lines of one sequence).</summary>
	internal const string ESCAPE_SEQUENCE = "\u001b[64L";

	/// <summary>The output of a device whose shell asks for a new password in place of the banner, when no other output was given.</summary>
	internal const string EXPIRED_PASSWORD_OUTPUT = "WARNING: Your password has expired.\r\nYou must change your password now and log in again!\r\nChanging password for user.\r\nCurrent password: ";

	// The longest delay or gap: a year of the manual clock, which a test never reaches, so the moment of release (the clock now plus the delay) cannot overflow.
	private static readonly TimeSpan _maximumTime = TimeSpan.FromDays(365);

	private readonly Rule[] _rules;

	private FaultPlan(Rule[] rules, string? expiredPassword)
	{
		_rules = rules;
		ExpiredPasswordOutput = expiredPassword;
	}

	/// <summary>Gets the description of a healthy device: no fault at all.</summary>
	/// <value>The shared empty description; derive the description of a test from it.</value>
	public static FaultPlan Empty { get; } = new([], null);

	/// <summary>Gets the output that replaces the first text of the device, or <see langword="null"/> when the password has not expired.</summary>
	internal string? ExpiredPasswordOutput { get; }

	/// <summary>Adds a fault: the connection drops when the session writes a line, before the line reaches the device.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <remarks>The write fails with a <see cref="DeviceConnectionException"/> and the transport reports itself closed from then on; the session is poisoned as docs/dev/nettiller/design-rules.md says of an operation that ends in a closed channel (section 17.1). The device never saw the line: a commit line that is dropped this way changed nothing on it.</remarks>
	public FaultPlan DropBefore(string line)
	{
		CheckLine(line);

		return With(FaultKind.DropBefore, line, TimeSpan.Zero, 0);
	}

	/// <summary>Adds a fault: the connection drops right after the session wrote a line, before any of the answer is read.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <remarks>The write succeeds and the device acts on the line, but the session never reads the answer: the text is withheld and the transport reports itself closed; the session is poisoned as docs/dev/nettiller/design-rules.md says of an operation that ends in a closed channel (section 17.1). A commit line that is dropped this way is in force on the device while the session does not know it.</remarks>
	public FaultPlan DropAfter(string line)
	{
		CheckLine(line);

		return With(FaultKind.DropAfter, line, TimeSpan.Zero, 0);
	}

	/// <summary>Adds a fault: the device answers a line late.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <param name="delay">How long after the write the whole answer is released, on the manual clock: longer than zero and at most 365 days.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is zero, negative or longer than 365 days.</exception>
	/// <remarks>
	/// A session that waits longer than <paramref name="delay"/> gets the answer once the manual clock has advanced by the delay; a session that waits less times out first. Nothing sleeps. The whole answer is held back, the echo of the line included: a session that waits for the echo of a
	/// command first (the read timeout, at most 10 s) times out on the echo when the delay is longer than that wait. To delay the reply and not the echo, use <see cref="SplitPrompt"/> with a tail that holds the reply and the prompt.
	/// </remarks>
	public FaultPlan Delay(string line, TimeSpan delay)
	{
		CheckLine(line);
		CheckTime(delay, nameof(delay), "delay");

		return With(FaultKind.Delay, line, delay, 0);
	}

	/// <summary>Adds a fault: the answer to a line is replaced by a flood of garbage that never ends in a prompt.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <param name="characters">The least number of characters of the flood; it is made of whole lines of noise of fifteen characters each, so it can be a few characters longer. The output limit counts after line-feed normalization, which takes the carriage return off each line, so a line counts fourteen characters; the flood has to count more than the limit of the session to end in it.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="characters"/> is zero or negative.</exception>
	/// <remarks>The device still acts on the line. The flood is readable at once and replaces the answer, so no prompt follows it and a read that waits for the prompt gives up at its output limit (<c>MaxBufferedOutputLength</c>) when the flood counts more than the limit, and at its timeout when it does not.</remarks>
	public FaultPlan FloodGarbage(string line, int characters)
	{
		CheckLine(line);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(characters);

		return With(FaultKind.FloodGarbage, line, TimeSpan.Zero, characters);
	}

	/// <summary>Adds a fault: the answer to a line is replaced by a flood of terminal escape sequences.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <param name="characters">The least number of characters of the flood; it is made of whole sequences of five characters, so it can be a few characters longer. It has to be more than the output limit of the session for a platform that keeps escape sequences, as the limit counts what the caller sees; a platform that removes them counts the lines that each sequence expands to.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="characters"/> is zero or negative.</exception>
	/// <remarks>
	/// The sequence is an insert-line sequence. The read loops count the characters after escape sequences are removed (docs/guide/nettiller/03-options.md, the row of <c>MaxBufferedOutputLength</c>): a platform that removes escape sequences counts each sequence as the lines it expands to, which is more than its
	/// five characters, and a platform that keeps them counts the characters as they came. A flood that is longer than the limit reaches it on both; a shorter one ends in a read timeout on the platform that keeps them.
	/// </remarks>
	public FaultPlan FloodAnsi(string line, int characters)
	{
		CheckLine(line);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(characters);

		return With(FaultKind.FloodAnsi, line, TimeSpan.Zero, characters);
	}

	/// <summary>Adds a fault: the end of the answer to a line, which is the prompt, arrives in a second piece after a gap.</summary>
	/// <param name="line">The line, without its line ending, that triggers the fault.</param>
	/// <param name="tail">How many characters at the end of the answer are held back and released later.</param>
	/// <param name="gap">How long after the write the last piece is released, on the manual clock: longer than zero and at most 365 days.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="tail"/> is zero or negative, or <paramref name="gap"/> is zero, negative or longer than 365 days.</exception>
	/// <remarks>
	/// The rest of the answer is readable at once. When the answer is not longer than <paramref name="tail"/> the whole of it waits for the gap. A read that takes the prompt it has for unfinished waits for the next piece at most 250 ms (docs/dev/nettiller/design-rules.md, section 17.1: "at most 250 ms
	/// per piece and 2 s in all"), so a gap of up to 250 ms is assembled and a longer one is not waited for. The answer is cut in two and no more, so the fault gives the read one piece to wait for and never reaches the 2 s in all. A read that has no prompt to take for unfinished (the
	/// answer to the line that enters a mode, which the first piece does not match) waits for the piece like any other wait, for as long as its own timeout allows.
	/// </remarks>
	public FaultPlan SplitPrompt(string line, int tail, TimeSpan gap)
	{
		CheckLine(line);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tail);
		CheckTime(gap, nameof(gap), "gap");

		return With(FaultKind.SplitPrompt, line, gap, tail);
	}

	/// <summary>Adds a fault: the password of the account has expired, so the shell asks for a new one in place of its banner and prompt.</summary>
	/// <returns>A new description with the fault added, which shows the usual question of a program that changes a password.</returns>
	/// <remarks>The first text that the device sends is replaced by the question, and the device says nothing more on that connection: the program that changes the password reads what the session writes and answers none of it, so the text that the wrapped device makes readable afterwards is discarded. A second call replaces the output of the first.</remarks>
	public FaultPlan ExpirePassword() => ExpirePassword(EXPIRED_PASSWORD_OUTPUT);

	/// <summary>Adds a fault: the password of the account has expired, so the shell shows the given output in place of its banner and prompt.</summary>
	/// <param name="output">The text of the device, which ends in the question that its program asks for a new password.</param>
	/// <returns>A new description with the fault added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="output"/> is empty or white space.</exception>
	/// <remarks>The first text that the device sends is replaced by <paramref name="output"/>, and the device says nothing more on that connection: the text that the wrapped device makes readable afterwards is discarded, whatever the output is. A second call replaces the output of the first.</remarks>
	public FaultPlan ExpirePassword(string output)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(output);

		return new FaultPlan(_rules, output);
	}

	/// <summary>Finds the fault that belongs to a written line.</summary>
	/// <param name="line">The line that was written, without its line ending.</param>
	/// <returns>The first fault that was added for exactly that line, or <see langword="null"/> when no fault belongs to it.</returns>
	internal Rule? Match(string line)
	{
		foreach (Rule rule in _rules)
		{
			if (string.Equals(rule.Line, line, StringComparison.Ordinal))
			{
				return rule;
			}
		}

		return null;
	}

	// The line comes first: a call with a missing line and a bad number reports the line.
	private static void CheckLine(string line) => ArgumentException.ThrowIfNullOrWhiteSpace(line);

	private static void CheckTime(TimeSpan time, string name, string what)
	{
		if (time <= TimeSpan.Zero || time > _maximumTime)
		{
			throw new ArgumentOutOfRangeException(name, time, $"The {what} must be longer than zero and not longer than 365 days.");
		}
	}

	private FaultPlan With(FaultKind kind, string line, TimeSpan time, int size) =>
		new([.. _rules, new Rule(kind, line, time, size)], ExpiredPasswordOutput);
}
