// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Sends one command and returns its output.</summary>
	/// <param name="command">The command line, without a line terminator.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the command result: the output with the echo of the command and the trailing prompt removed unless the options keep them.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is empty, or holds a line break or a control character; nothing was sent.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the command (see
	/// <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent, and the shell state is still known.
	/// <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/> when no command of the
	/// caller was sent on this session before, and <see cref="DeviceStateImpact.Unknown"/> when one was, because the
	/// session cannot tell whether it changed the device.</exception>
	/// <exception cref="DeviceReadTimeoutException">The echo or the end of the output did not arrive within the read timeout.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before the end of the output was detected.</exception>
	/// <exception cref="DeviceReadException">The reply stopped where the device waits for input instead of at its prompt
	/// (see the remarks); the exception is not retriable and the shell is at its prompt again. Or a read failed: the
	/// channel closed, or a pattern ran out of match time (the inner exception is then the
	/// <see cref="RegexMatchTimeoutException"/>), which is not retriable once the command was written, because the device
	/// may have run it.</exception>
	/// <remarks>
	/// <para>
	/// On a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) the output, the prompt and
	/// the parsed records are those of the redacted text, while the session decides on the text as the device printed it. A
	/// reply that did not reach the prompt makes the next reply of the session masked whole.
	/// </para>
	/// <para>
	/// The command can be any command, so from its write on no failure of the call is retriable (<see cref="NetTillerException.IsRetriable"/>), a read that timed out or a closed channel included: the device may have run it. A failure before that, while
	/// the prompt is found, keeps the retriability of its type. So does every failure of a command that the caller declares as only reading (<see cref="CommandOptions.Intent"/>), and of a configuration retrieval, which says that itself.
	/// </para>
	/// <para>
	/// A platform whose device stops and waits for input in the middle of a reply describes it (<see cref="PromptSpec.ArgumentQuestionPattern"/>, <see cref="PromptSpec.PagerPattern"/>), and the read then ends there too, unless the caller
	/// names the end of the reply (<see cref="CommandOptions.ReplyEndPattern"/>). The session answers in the one way that ends the command (the interrupt sequence for a question, the quit key for a pager), reads to the prompt,
	/// and throws a <see cref="DeviceReadException"/>: the output a pager cut short is never returned as if it were complete, and no other line is written while the device waits. Where the question asks for a confirmation
	/// (<see cref="PromptSpec.ArgumentQuestionAsksConfirmation"/>) the message quotes it and the impact on the device is <see cref="DeviceStateImpact.Unknown"/>.
	/// </para>
	/// <para>
	/// A reply that holds one of the texts of <see cref="CommandOptions.FailedWhenContains"/> is returned, not thrown: the result has <see cref="CommandResult.Failed"/> set and <see cref="CommandResult.FailureMatch"/> names the text.
	/// <see cref="CommandResult.StartedAt"/> and <see cref="CommandResult.FinishedAt"/> are read from the time provider of the session.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.DryRun"/> the command is checked and shown to the write gate as for a send, and the call then returns before anything is written: no Enter, no command, no read. The result is the planned one
	/// (<see cref="CommandResult.IsDryRun"/>, <see cref="CommandResult.PlannedText"/>), and the state of the shell is unchanged.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.ParseOutput"/> the token also reaches the output parser, after the whole reply was read. A cancellation while the reply is parsed ends the call with <see cref="OperationCanceledException"/> and leaves
	/// the shell at its prompt, so the session stays usable.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task<CommandResult> SendCommandAsync(string command, CommandOptions? options = null, CancellationToken cancellationToken = default) =>
		RunCommandAsync(command, options, WriteOrigin.Caller, cancellationToken);

	/// <summary>Sends one command that the engine chose itself and returns its output.</summary>
	/// <param name="command">The command line, without a line terminator.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the command result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is empty, or holds a line break or a control character; nothing was sent.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <remarks>
	/// This is <see cref="SendCommandAsync"/> for a command that no caller of the session chose: the commands a file transfer runs on the device. The command runs exactly as it does there; only its origin differs, so
	/// it is the engine's text and not the caller's. This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	internal Task<CommandResult> SendEngineCommandAsync(string command, CommandOptions? options, CancellationToken cancellationToken) =>
		RunCommandAsync(command, options, WriteOrigin.Engine, cancellationToken);

	private Task<CommandResult> RunCommandAsync(string command, CommandOptions? options, WriteOrigin origin, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(command);
		ThrowIfDisposed();
		ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(command)));

		CommandOptions effective = options ?? new CommandOptions();
		// The text of a command that the engine sends for its own use is the engine's to read; what a caller asked for is the caller's, and leaves the engine redacted when the session says so.
		bool redact = origin == WriteOrigin.Caller;
		return RunAsync<CommandResult>(
			_driver.Platform.Timing.CommandSettle,
			token => SendCommandCoreAsync(command, effective, origin, redact, token),
			cancellationToken);
	}

	/// <summary>Asks the write gate about a command of a caller, and refuses it when the gate does not allow it. The text of the engine is never asked about.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command, which decide whether the session normalizes it.</param>
	/// <param name="origin">Whose text it is.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the command may be written.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the command; nothing of it was written. When the
	/// session already sent commands of its caller (<see cref="HasSentCommands"/>) or something that changes the device
	/// (<see cref="HasSentChanges"/>), <see cref="NetTillerException.DeviceStateImpact"/> is
	/// <see cref="DeviceStateImpact.Unknown"/>, because they may have changed the device; otherwise it is
	/// <see cref="DeviceStateImpact.None"/>.</exception>
	private ValueTask AdmitCommandAsync(string command, CommandOptions options, WriteOrigin origin, CancellationToken cancellationToken) =>
		origin == WriteOrigin.Caller ? AdmitAsync(WriteKind.Command, PlannedTextOf(command, options), HasSentCommands || HasSentChanges, cancellationToken) : ValueTask.CompletedTask;

	/// <summary>Notes that the session is about to hand a command of its caller to the device.</summary>
	/// <param name="origin">Whose text the command is; only a command of the caller is noted.</param>
	/// <param name="intent">What the call declares about the command (<see cref="CommandOptions.Intent"/>); a configuration retrieval declares that it reads. Only the retry class of a later failure depends on it.</param>
	/// <remarks>The note is made before the write and not after the reply, so a command whose write or reply failed still counts: it may have reached the device.</remarks>
	private void NoteCommandSent(WriteOrigin origin, CommandIntent intent)
	{
		if (origin == WriteOrigin.Caller)
		{
			Volatile.Write(ref _commandsSent, 1);

			// A command of the caller can be any command, as the lease failure policy treats it too: it counts as a change, so no failure from here on is retriable. Not when the call declares that it only reads; any other value counts as a change.
			if (intent != CommandIntent.ReadOnly)
			{
				_context.NoteChange();
			}
		}
		else if (EngineCommandsChangeDevice)
		{
			_context.WatchChanges();
		}
	}

	/// <summary>Gets or sets whether the commands that the engine sends now change the device (a staging directory, a move over a file, a delete), unlike the commands of its own that only read.</summary>
	/// <value><see langword="false"/> unless the code that sends such a command sets it for the time of that command.</value>
	internal bool EngineCommandsChangeDevice { get; set; }

	/// <summary>Gets the text that a send of a command writes, without its line terminator: the text the write gate is asked about and the text a dry run reports.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command, which decide whether the session normalizes it.</param>
	/// <returns>The command without the white space at its end while <see cref="CommandOptions.AppendEnter"/> is on, otherwise the command as it was passed.</returns>
	private static string PlannedTextOf(string command, CommandOptions options) => options.AppendEnter ? command.TrimEnd() : command;

	/// <summary>Creates the result of a command that was planned and not sent.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command.</param>
	/// <returns>A result with <see cref="CommandResult.IsDryRun"/> set, the text a send would have written, an empty output, and no duration: the time of the session when the command was planned is both its start and its end.</returns>
	private CommandResult PlanCommand(string command, CommandOptions options)
	{
		DateTimeOffset plannedAt = _context.TimeProvider.GetUtcNow();
		return new CommandResult
		{
			Command = command,
			Output = string.Empty,
			StartedAt = plannedAt,
			FinishedAt = plannedAt,
			IsDryRun = true,
			PlannedText = PlannedTextOf(command, options),
		};
	}

	// Asks the write gate, and sends the command in the scope that the driver says the device takes it in.
	private async ValueTask<CommandResult> SendCommandCoreAsync(string command, CommandOptions options, WriteOrigin origin, bool redact, CancellationToken cancellationToken)
	{
		await AdmitCommandAsync(command, options, origin, cancellationToken).ConfigureAwait(false);

		if (options.DryRun)
		{
			return PlanCommand(command, options);
		}

		bool scoped = await _driver.EnterCommandScopeAsync(_context, command, cancellationToken).ConfigureAwait(false);
		CommandResult result;
		try
		{
			result = options.ReadUntilQuiet
				? await ExchangeUntilQuietAsync(command, options, origin, redact, cancellationToken).ConfigureAwait(false)
				: await ExchangeUntilPromptAsync(command, options, origin, redact, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (scoped && ReferenceEquals(Volatile.Read(ref _shellSafeFailure), ex))
		{
			await LeaveCommandScopeAfterFailureAsync(ex).ConfigureAwait(false);
			throw;
		}

		if (scoped)
		{
			await _driver.LeaveCommandScopeAsync(_context, cancellationToken).ConfigureAwait(false);
		}

		return result;
	}

	// The shell is at its prompt, so the scope is left before the failure reaches the caller; a shell that cannot be brought back is given up.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of the command is the one that must reach the caller.")]
	private async ValueTask LeaveCommandScopeAfterFailureAsync(Exception failure)
	{
		try
		{
			// Not the token of the caller: the failure can be its cancellation. The read timeout bounds the wait.
			await _driver.LeaveCommandScopeAsync(_context, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			NetTillerLog.IgnoredFailure(_logger, ex, DeviceType);
			// The failure no longer says that the shell is at its prompt.
			Volatile.Write(ref _shellSafeFailure, null);
			GiveUp(failure);
		}
	}
}
