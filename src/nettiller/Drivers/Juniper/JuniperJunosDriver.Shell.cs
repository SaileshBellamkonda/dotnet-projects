// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <content>The shell: reaching the CLI from the shell a login can land in, and the helpers that open a shell from the CLI and leave it.</content>
internal sealed partial class JuniperJunosDriver
{
	// The limit a sibling driver puts on its own expressions; a prompt is matched in far less.
	private const int REGEX_TIMEOUT_MILLISECONDS = 500;

	// The CLI prompt of operational mode, the only mode that "cli" and the exit of a shell lead to. A "#" is left out, because the shell of root can end in it.
	private const string OPERATIONAL_PROMPT_PATTERN = @"^[^\s@]+@[^\r\n]*>[ \t]*\z";

	// A bare "%", or "root@" up to a "%", "#" or "$". The configuration prompt of root has that shape too, and the "[edit]" line above it tells the two apart.
	private const string LOGIN_SHELL_PROMPT_PATTERN = @"^(?<!\[edit[^\]\r\n]*\][ \t\r]*\n)[ \t]*(?:%|root@[^\r\n]*[%#$])[ \t\r]*\z";

	/// <summary>Brings a session that may be in a shell to the CLI.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the device output of the <c>cli</c> command; empty when none was written.</returns>
	/// <exception cref="DeviceReadTimeoutException">Thrown when the device shows no prompt, or shows no CLI prompt after <c>cli</c>.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal static Task<string> StartCliAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, (context, token) => StartCliAsync(context, wait: null, token), cancellationToken);
	}

	/// <summary>Opens a shell from the CLI with <c>start shell sh</c>.</summary>
	/// <param name="session">The session, which is at the CLI prompt.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the device output up to and including the prompt of the shell.</returns>
	/// <exception cref="DeviceReadTimeoutException">Thrown when no shell prompt follows the command.</exception>
	/// <remarks>
	/// <para>
	/// The command is written whatever the session is doing: a session that is in a shell already writes it again and reads whatever prompt the shell shows next. Nothing else is written, and no Enter asks for the
	/// state first.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static Task<string> OpenShellAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, StartShellAsync, cancellationToken);
	}

	/// <summary>Leaves a shell that was opened from the CLI with <c>exit</c>.</summary>
	/// <param name="session">The session, which is in the shell.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the device output up to and including the CLI prompt.</returns>
	/// <exception cref="DeviceReadException">Thrown when the session was at the CLI: <c>exit</c> there logs the session out, and the channel closes before a prompt comes.</exception>
	/// <remarks>
	/// <para>The command is written whatever the session is doing; the session is not asked where it is first.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static Task<string> CloseShellAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, LeaveShellAsync, cancellationToken);
	}

	private static DriverRead LoginPromptRead(TimeSpan? wait) => DriverRead.ToPattern(JunosPlatform.LOGIN_PROMPT_PATTERN, timeout: wait);

	// The wait is the one of the preparation, or null for a caller of an open session.
	private static async ValueTask<string> StartCliAsync(DriverContext context, TimeSpan? wait, CancellationToken cancellationToken)
	{
		string prompt = await ReadPromptLineAsync(context, wait, cancellationToken).ConfigureAwait(false);
		if (!IsLoginShellPrompt(prompt))
		{
			return string.Empty;
		}

		await context.WriteLineAsync(JunosPlatform.CLI_COMMAND, cancellationToken).ConfigureAwait(false);

		// No echo is asked for and no quiet window is paid: only the CLI draws this prompt, and the command that follows is matched to its own echo.
		DriverRead read = DriverRead.ToPattern(OPERATIONAL_PROMPT_PATTERN, RegexOptions.Multiline, wait) with { Settle = TimeSpan.Zero };
		DriverReadResult reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, reply);
		return reply.Text;
	}

	// Presses Enter and reads up to the prompt that answers: what ended the first read may be a piece of a banner, so it decides nothing.
	private static async ValueTask<string> ReadPromptLineAsync(DriverContext context, TimeSpan? wait, CancellationToken cancellationToken)
	{
		await context.WriteLineAsync(string.Empty, cancellationToken).ConfigureAwait(false);

		// A preparation goes on from the CLI or from a login shell only. Other text that ends like a prompt is read past, and the shell of another user runs into the timeout before a setting is written to it.
		DriverRead read = wait is null
			? LoginPromptRead(wait)
			: new DriverRead { Patterns = [LineAt(OPERATIONAL_PROMPT_PATTERN), LineAt(LOGIN_SHELL_PROMPT_PATTERN)], Timeout = wait };
		DriverReadResult reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, reply);
		return reply.Text;

		static ReadPattern LineAt(string pattern) => new() { Pattern = pattern, Options = RegexOptions.Multiline, Role = ReadPatternRole.Expect };
	}

	private static bool IsLoginShellPrompt(string prompt) => LoginShellPrompt().IsMatch(prompt);

	private static ValueTask<string> StartShellAsync(DriverContext context, CancellationToken cancellationToken) =>
		RunShellCommandAsync(context, JunosPlatform.SHELL_COMMAND, DriverRead.ToPattern(JunosPlatform.SHELL_PROMPT_PATTERN), cancellationToken);

	private static ValueTask<string> LeaveShellAsync(DriverContext context, CancellationToken cancellationToken) =>
		RunShellCommandAsync(context, JunosPlatform.SHELL_EXIT_COMMAND, DriverRead.ToPattern(OPERATIONAL_PROMPT_PATTERN, RegexOptions.Multiline), cancellationToken);

	// The echo is read first, so that a prompt that was drawn late cannot pass for the reply to the command.
	private static async ValueTask<string> RunShellCommandAsync(DriverContext context, string command, DriverRead reply, CancellationToken cancellationToken)
	{
		await context.WriteLineAsync(command, cancellationToken).ConfigureAwait(false);

		string echo = string.Empty;
		if (context.VerifiesEcho)
		{
			DriverReadResult echoed = await context.ReadUntilAsync(EchoOf(command), cancellationToken).ConfigureAwait(false);
			RequireComplete(context, echoed);
			echo = echoed.Text;
		}

		DriverReadResult answered = await context.ReadUntilAsync(reply, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, answered);
		return echo + answered.Text;
	}

	[GeneratedRegex(LOGIN_SHELL_PROMPT_PATTERN, RegexOptions.Multiline | RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex LoginShellPrompt();
}
