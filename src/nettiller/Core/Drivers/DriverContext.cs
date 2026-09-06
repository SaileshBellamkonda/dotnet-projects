// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What a driver hook can do to a device session: write, read, type a secret, and look at the prompt, the mode, and the platform description.
/// </summary>
/// <remarks>
/// <para>
/// The algorithms that data cannot express (a login that shows a dialog, a commit that asks questions, a block structure) are <see langword="protected virtual"/> hooks of the driver base
/// class, and each receives a context. The engine supplies an implementation that owns the session; a test derives its own to drive a hook without a device. A hook uses only this surface:
/// it cannot reach the transport, the read buffer, or the credentials, so it cannot bypass the limits, the scrubbing, or the logging the engine applies.
/// </para>
/// <para>
/// <b>Writes.</b> <see cref="WriteLineAsync"/> sends one logical line followed by the platform's Enter sequence in a single transport write, and is the only way to send a command that the
/// engine's policy and transcript should see. <see cref="WriteAsync"/> sends raw text (an answer such as <c>y</c> to a question, an interrupt) and appends nothing. <see cref="WriteSecretAsync(DriverSecret, CancellationToken)"/>
/// types a secret the session owns: the hook names it and never holds its text, and the engine keeps it out of logs, transcripts, and exception text.
/// </para>
/// <para>
/// <b>Reads.</b> <see cref="ReadUntilAsync"/> waits for a set of patterns with an absolute time budget, and reports why it stopped. Nothing in a hook sleeps: every wait is a read, bounded by the
/// time budget and by the cancellation token, and time is measured only with <see cref="TimeProvider"/>.
/// </para>
/// <para>
/// <b>State.</b> <see cref="CurrentPrompt"/>, <see cref="BasePrompt"/>, and <see cref="Mode"/> describe the prompt the engine read; they are updated by the engine, never set by a hook.
/// A hook asks the engine to look again with <see cref="ProbePromptAsync"/> or <see cref="RebasePromptAsync"/>. <see cref="Descriptor"/> is the platform description the driver was built from.
/// </para>
/// <para>
/// The surface a test fake needs is public, so that an implementation in another assembly (a test fake, a recording wrapper) is possible; the constructor is protected. Some members are
/// <see langword="internal virtual"/>, among them <c>PromptIsCurrent</c>, <c>ReadSettle</c>, the <c>WriteSecretAsync</c> overload that takes a terminator, <c>Pattern</c>, <c>LimitExceeded</c>,
/// <c>Scrub</c> and <c>AbandonShell</c>. They have defaults that suit a fake, and only an implementation in this assembly can override them. <see cref="ShellStateKnown"/> is public and virtual: a driver reads it, and an implementation
/// in another assembly may override it.
/// </para>
/// </remarks>
public abstract class DriverContext
{
	private PatternCache? _patterns;

	/// <summary>Initializes a new instance of the <see cref="DriverContext"/> class.</summary>
	protected DriverContext()
	{
	}

	/// <summary>Gets the description of the platform the session talks to.</summary>
	/// <value>The descriptor of the driver.</value>
	public abstract PlatformDescriptor Descriptor { get; }

	/// <summary>Gets the clock of the session.</summary>
	/// <value>The time provider all waits and time budgets are measured with.</value>
	public abstract TimeProvider TimeProvider { get; }

	/// <summary>Gets the logger of the session.</summary>
	/// <value>A logger whose category belongs to NetTiller. A hook logs lifecycle facts only and never device text at <see cref="LogLevel.Information"/> or above.</value>
	public abstract ILogger Logger { get; }

	/// <summary>Gets the last prompt the engine read.</summary>
	/// <value>The prompt text, trimmed; empty before the first prompt was read. It is device text: do not put it in a message.</value>
	public abstract string CurrentPrompt { get; }

	/// <summary>Gets the mode of the session, as the last prompt shows it.</summary>
	/// <value>The mode the rules of <see cref="PromptSpec.Modes"/> assign to <see cref="CurrentPrompt"/>; <see cref="PlatformMode.Unknown"/> before the first prompt or after a failed read.</value>
	public abstract PlatformMode Mode { get; }

	/// <summary>Gets the last prompt as the device printed it, all its lines.</summary>
	/// <value>The prompt block; it is the same as <see cref="CurrentPrompt"/> for a platform whose prompt is one line. It is device text: do not put it in a message.</value>
	/// <remarks>A platform that shows the state of its candidate in a line above the prompt (the <see cref="CommitSpec.DirtyPattern"/> of such a platform is matched against this block) has more here than in <see cref="CurrentPrompt"/>.</remarks>
	public virtual string PromptBlock => CurrentPrompt;

	/// <summary>Gets the base prompt: the prompt without its terminator.</summary>
	/// <value>The base prompt the last <see cref="RebasePromptAsync"/> found; empty before that. It is device text: do not put it in a message.</value>
	public abstract string BasePrompt { get; }

	/// <summary>Gets the mode the session was in when it became ready.</summary>
	/// <value>The mode of the first prompt after login. A session that logs in as a privileged user starts in the enable mode and never leaves it.</value>
	public abstract PlatformMode InitialMode { get; }

	/// <summary>Gets whether the session reads the echo of a line it wrote before it reads the reply.</summary>
	/// <value><see langword="true"/> by default. A connection that turns the command verification off makes it <see langword="false"/>: the echo is then the start of the text a reply read searches.</value>
	/// <remarks>A flow that sends a line and judges the reply (a commit, a save) reads the echo first when this is set, so a pattern in the text of the line (a comment that reads like a prompt) cannot end the read of the reply.</remarks>
	public virtual bool VerifiesEcho => true;

	/// <summary>Gets whether the engine can still vouch for the state of the shell.</summary>
	/// <value>
	/// <see langword="false"/> once an operation of the session ended in a way that may have left a command half-typed, a block open, or a question unanswered (see <c>DeviceSession.IsShellStateKnown</c>); it never becomes
	/// <see langword="true"/> again. The base implementation, which has no session around it, always says <see langword="true"/>.
	/// </value>
	/// <remarks>A driver whose platform keeps state in the shell (a block that collects lines until it ends) uses it to look at the prompt before it relies on what it last read.</remarks>
	public virtual bool ShellStateKnown => true;

	/// <summary>Gets whether the last prompt the engine read still shows where the session is, so that <see cref="Mode"/> answers what a probe would ask.</summary>
	/// <value>
	/// <see langword="true"/> only when the last read of the session ended at that prompt, nothing was written and nothing was read after it, nothing arrived behind it, no read of the session ever failed, ran
	/// out of time, or reached the output limit, the engine still vouches for the shell (<see cref="ShellStateKnown"/>), and less time than one <see cref="TimingSpec.ModeCheckSettle"/> passed since it was read.
	/// The base implementation, which has no session around it, always says <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The close uses it to skip the Enter that asks for the mode before the logout. A session that waited longer (an idle session of a pool, a caller that paused) may face a device that timed out its shell or
	/// printed a notice, and the probe asks again.
	/// </remarks>
	internal virtual bool PromptIsCurrent => false;

	/// <summary>Gets how long a read of the running operation watches the channel after its pattern matched, when the request names no time of its own.</summary>
	/// <value>The settle time of the operation (<see cref="TimingSpec.ModeCheckSettle"/> while a mode changes and while the session closes, <see cref="TimingSpec.CommandSettle"/> for commands and configuration sets);
	/// <see cref="TimeSpan.Zero"/> for a context without a session around it.</value>
	/// <remarks>The flows of the modes use it to tell whether a prompt that ended a reply had the time to be drawn again: only then is it the last prompt of the reply.</remarks>
	internal virtual TimeSpan ReadSettle => TimeSpan.Zero;

	/// <summary>Gets the user name the session was opened with.</summary>
	/// <value>The user name of the connection, or <see langword="null"/> when it has none (and for a context that does not know it, which is the default). It is not a secret, but it is the account of a person: do not put it in a message.</value>
	/// <remarks>A hook that answers a question for the user name of the device (a second login the platform asks for after the transport authenticated) types it with <see cref="WriteLineAsync"/>; the password is typed with <see cref="WriteSecretAsync(DriverSecret, CancellationToken)"/>.</remarks>
	public virtual string? Username => null;

	/// <summary>Gets whether an enable secret was configured for the session.</summary>
	/// <value><see langword="true"/> when <see cref="WriteSecretAsync(DriverSecret, CancellationToken)"/> can type <see cref="DriverSecret.PrivilegedModeSecret"/>; <see langword="false"/> by default.</value>
	/// <remarks>A platform that reaches the privileged mode in another way when it has no secret (a login exchange) asks first, because typing a secret that is not there fails the session instead of choosing the other way.</remarks>
	public virtual bool HasPrivilegedModeSecret => false;

	/// <summary>Writes one logical line to the device, followed by the platform's Enter sequence.</summary>
	/// <param name="line">The line, without a line terminator.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>The line is sent in one transport write. An implementation refuses a line that holds a line break or a control character other than a tab.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask WriteLineAsync(string line, CancellationToken cancellationToken = default);

	/// <summary>Writes raw text to the device and appends nothing.</summary>
	/// <param name="text">The text, for example <c>y</c>, an Enter sequence, or an interrupt.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>Use it for answers and control sequences. It is not a way to send a command; use <see cref="WriteLineAsync"/> for that.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask WriteAsync(string text, CancellationToken cancellationToken = default);

	/// <summary>Types a secret of the session, followed by the platform's Enter sequence, without exposing it.</summary>
	/// <param name="secret">Which secret to type.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// The text of the secret never reaches the hook, a log, a transcript, or an exception message. A session that has no such secret configured fails with a
	/// <see cref="DeviceAuthenticationException"/> instead of typing an empty line, because an empty answer to a password prompt can lock an account.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask WriteSecretAsync(DriverSecret secret, CancellationToken cancellationToken = default);

	/// <summary>Types a secret of the session, followed by a line end of the caller's choosing instead of the Enter sequence of the platform.</summary>
	/// <param name="secret">Which secret to type.</param>
	/// <param name="terminator">What ends the line: carriage returns and line feeds.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceAuthenticationException">The session has no secret of that kind; nothing is typed.</exception>
	/// <remarks>
	/// The login dialog ends the password with a lone carriage return: the line feed of a carriage return and line feed pair would arrive as a key of its own, in the middle of the next prompt. The
	/// base implementation, which has no session around it, ignores the terminator and types as <see cref="WriteSecretAsync(DriverSecret, CancellationToken)"/> does.
	/// </remarks>
	internal virtual ValueTask WriteSecretAsync(DriverSecret secret, string terminator, CancellationToken cancellationToken) =>
		WriteSecretAsync(secret, cancellationToken);

	/// <summary>Reads from the device until one of the patterns of the request matches.</summary>
	/// <param name="request">What to wait for and for how long.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the text collected and the reason the read stopped.</returns>
	/// <remarks>
	/// <para>
	/// The read is pattern first, then settle: it ends at the first match and then watches the channel for the settle time of the request (or the engine default). A read that runs out of
	/// time throws a <see cref="DeviceReadTimeoutException"/> unless the request sets <see cref="DriverRead.ThrowOnTimeout"/> to <see langword="false"/>. A read that reaches the output limit
	/// returns with <see cref="DriverReadResult.Truncated"/> set, and the hook must not draw a conclusion from the text.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask<DriverReadResult> ReadUntilAsync(DriverRead request, CancellationToken cancellationToken = default);

	/// <summary>Sends Enter, reads the prompt, and updates <see cref="CurrentPrompt"/> and <see cref="Mode"/>.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the mode the new prompt shows.</returns>
	/// <remarks>
	/// <para>
	/// A hook uses it to check where the session is before and after a mode change. It drops the text that has arrived and not been read (a stale prompt must not answer the Enter key), writes only the Enter sequence, reads to the end of the prompt line, and leaves <see cref="BasePrompt"/> alone.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask<PlatformMode> ProbePromptAsync(CancellationToken cancellationToken = default);

	/// <summary>Drops the output that has not been read, sends Enter, reads the prompt, and makes it the base prompt.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the mode the new prompt shows.</returns>
	/// <remarks>
	/// <para>
	/// A hook uses it after a change that can change the shape of the prompt (a privilege escalation, a new CLI mode). It updates <see cref="BasePrompt"/>, <see cref="CurrentPrompt"/>, and
	/// <see cref="Mode"/>, and throws a <see cref="DevicePromptNotFoundException"/> when the prompt holds no terminator of the platform.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask<PlatformMode> RebasePromptAsync(CancellationToken cancellationToken = default);

	/// <summary>Gets the expression for a pattern of a flow.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <returns>A compiled expression with a match timeout. The engine's implementation shares the cache of the session.</returns>
	internal virtual Regex Pattern(string pattern, RegexOptions options) => (_patterns ??= new PatternCache()).Get(pattern, options);

	/// <summary>Gives the shell up: it may still wait for a secret, so whatever is written next could be taken for one.</summary>
	/// <remarks>The engine's implementation refuses every later write of the session and reports the shell state as not known. The base one, which writes to no shell, does nothing.</remarks>
	internal virtual void AbandonShell()
	{
	}

	/// <summary>Creates the exception for a read that reached the output limit.</summary>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none; it must not contain device output.</param>
	/// <returns>The exception, not yet thrown. The engine's implementation names the limit that applied; the base one names none.</returns>
	internal virtual DeviceOutputLimitExceededException LimitExceeded(string? note = null) => OutputLimit.Exceeded(0, note);

	/// <summary>Removes the secrets of the session from a text that goes into an exception.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The text with every secret masked; the base implementation knows none and returns the text as it is.</returns>
	internal virtual string Scrub(string? text) => text ?? string.Empty;

	/// <summary>Removes the secrets of the session from the output of the device that goes into an exception.</summary>
	/// <param name="output">The output, or <see langword="null"/>.</param>
	/// <returns>The output with every secret masked; the base implementation does what <see cref="Scrub"/> does.</returns>
	internal virtual string ScrubReply(string? output) => Scrub(output);

	/// <summary>Removes the secrets of the session from the text that an error pattern matched, which goes into an exception.</summary>
	/// <param name="matched">The text that matched.</param>
	/// <param name="output">The output that holds the match.</param>
	/// <param name="position">Where in <paramref name="output"/> the match is, or a negative number when it is not known.</param>
	/// <returns>The text with every secret masked. A session that redacts its output gives the whole lines at <paramref name="position"/> instead, redacted in their context, or the mask alone when the position is not known.</returns>
	internal virtual string ScrubMatched(string matched, string output, int position) => Scrub(matched);

	/// <summary>Reads from the device until the platform's prompt appears.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the text collected, ending with the prompt.</returns>
	/// <remarks>
	/// <para>Shorthand for <see cref="ReadUntilAsync"/> with <see cref="DriverRead.ToPrompt"/> and the session's read timeout.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public ValueTask<DriverReadResult> ReadUntilPromptAsync(CancellationToken cancellationToken = default) =>
		ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken);
}
