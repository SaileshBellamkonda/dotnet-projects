// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <content>The console output mode: reading it, switching it to standard output, putting it back, and the global scope that a device with virtual domains needs for all of it.</content>
internal sealed partial class FortinetDriver
{
	private const string OUTPUT_MODE_MORE = "more";

	private const string OUTPUT_MODE_STANDARD = "standard";

	private const string ROW_PADDING = " \t";

	// The padding, and the carriage return a row keeps when the session does not normalize line endings.
	private const string ROW_END = " \t\r";

	private const string ENTER_GLOBAL_COMMAND = "config global";

	private const string END_COMMAND = "end";

	private const string SHOW_CONSOLE_COMMAND = "show full-configuration system console";

	private const string CONSOLE_BLOCK_COMMAND = "config system console";

	private const string SET_OUTPUT_COMMAND = "set output ";

	private const string UNRECOGNISED_MODE_MESSAGE = "The console output mode reported by the device is not recognised, so the session cannot be prepared.";

	private const string SCOPE_NOT_CONFIRMED_MESSAGE = "The device did not confirm the change of CLI scope between the global level and the virtual domain level. On a device with virtual domains the account needs access to the global scope.";

	/// <summary>Turns paging off by switching the console output mode of the device to <c>standard</c>, unless it already is.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns an empty string: the replies of the device are not kept.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceModeException">The console output mode is not recognised, or the device did not confirm a change of CLI scope.</exception>
	/// <exception cref="DeviceReadTimeoutException">A command of the change was not answered.</exception>
	internal async ValueTask<string> TurnPagingOffAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (_standardOutput)
		{
			return string.Empty;
		}

		if (await ReadOutputModeAsync(context, cancellationToken).ConfigureAwait(false) == OUTPUT_MODE_STANDARD)
		{
			_standardOutput = true;
		}
		else
		{
			await SwitchToStandardAsync(context, cancellationToken).ConfigureAwait(false);
		}

		return string.Empty;
	}

	/// <summary>Reads the console output mode of the device.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <c>more</c> or <c>standard</c>.</returns>
	/// <exception cref="DeviceModeException">The reply holds no recognisable row for the mode, or the device did not confirm a change of CLI scope.</exception>
	private async ValueTask<string> ReadOutputModeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		if (_virtualDomains)
		{
			await EnterGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}

		string reply = await ReadConsoleSettingsAsync(context, cancellationToken).ConfigureAwait(false);

		// The scope is left before the reply is judged, so a reply that is refused does not leave the session in it.
		if (_virtualDomains)
		{
			await LeaveGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}

		return ModeOfSetStatement(reply) ?? throw new DeviceModeException(UNRECOGNISED_MODE_MESSAGE);
	}

	/// <summary>Asks the device for the configuration of the console, which shows the output mode on every release the driver supports.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reply, with its prompt.</returns>
	private static async ValueTask<string> ReadConsoleSettingsAsync(DriverContext context, CancellationToken cancellationToken)
	{
		string reply = await SendAsync(context, SHOW_CONSOLE_COMMAND, cancellationToken).ConfigureAwait(false);

		// With no echo to wait for, a prompt that arrives late ends the read before the answer. A reply that is the prompt and nothing else holds no settings, so they are still on their way.
		if (context.VerifiesEcho || !reply.AsSpan().Trim().SequenceEqual(context.CurrentPrompt))
		{
			return reply;
		}

		DriverReadResult settings = await context.ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken).ConfigureAwait(false);
		RequireComplete(context, settings);
		return settings.Text;
	}

	/// <summary>Switches the console output mode of the device from <c>more</c> to <c>standard</c> and remembers that the close has to put it back.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">The device did not confirm a change of CLI scope.</exception>
	private async ValueTask SwitchToStandardAsync(DriverContext context, CancellationToken cancellationToken)
	{
		if (_virtualDomains)
		{
			await EnterGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}

		await SetOutputModeAsync(context, OUTPUT_MODE_STANDARD, cancellationToken).ConfigureAwait(false);

		// Owed from the moment the block ended, whatever happens while the scope is left.
		_restoreOutputMode = true;
		_standardOutput = true;

		if (_virtualDomains)
		{
			await LeaveGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Sets the console output mode with the block that FortiOS applies when it ends.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="mode">The mode to set: <c>more</c> or <c>standard</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">The device rejected a line of the block (<see cref="DefaultErrorPattern"/>), so the mode was not applied.</exception>
	private static async ValueTask SetOutputModeAsync(DriverContext context, string mode, CancellationToken cancellationToken)
	{
		await SendConsoleLineAsync(context, CONSOLE_BLOCK_COMMAND, cancellationToken).ConfigureAwait(false);
		await SendConsoleLineAsync(context, SET_OUTPUT_COMMAND + mode, cancellationToken).ConfigureAwait(false);
		await SendConsoleLineAsync(context, END_COMMAND, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends one line of the console block and checks the reply for a rejection.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">The reply holds a rejection text.</exception>
	private static async ValueTask SendConsoleLineAsync(DriverContext context, string line, CancellationToken cancellationToken)
	{
		string reply = await SendAsync(context, line, cancellationToken).ConfigureAwait(false);
		if (RejectionRegex().IsMatch(reply))
		{
			throw new DeviceModeException($"The device rejected the line '{line}' while the console output mode was changed, so the mode was not applied.");
		}
	}

	[GeneratedRegex(ERROR_PATTERN, RegexOptions.Multiline | RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex RejectionRegex();

	/// <summary>Enters the global scope, where a device with virtual domains keeps the console settings.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">The device did not confirm the change (see <see cref="SendScopeLineAsync"/>).</exception>
	private async ValueTask EnterGlobalScopeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		// Marked before the write: a command that is cut off may have changed the scope all the same.
		_sendUnfinished = true;
		await SendScopeLineAsync(context, ENTER_GLOBAL_COMMAND, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Leaves the global scope.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">The device did not confirm the change (see <see cref="SendScopeLineAsync"/>).</exception>
	private async ValueTask LeaveGlobalScopeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		await SendScopeLineAsync(context, END_COMMAND, cancellationToken).ConfigureAwait(false);
		_sendUnfinished = false;
	}

	/// <summary>Sends a line that changes the CLI scope and requires the device to confirm it.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">No prompt came back (the inner exception is the read timeout), or the reply holds a rejection text.</exception>
	private static async ValueTask SendScopeLineAsync(DriverContext context, string line, CancellationToken cancellationToken)
	{
		try
		{
			await SendUnwrappedScopeLineAsync(context, line, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceReadTimeoutException ex)
		{
			throw new DeviceModeException(SCOPE_NOT_CONFIRMED_MESSAGE, ex);
		}
	}

	/// <summary>Sends a line that changes the CLI scope and leaves a timeout as it is, so that the session gives the shell up: the scope it is in is not known.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceReadTimeoutException">No prompt came back.</exception>
	/// <exception cref="DeviceModeException">The reply holds a rejection text.</exception>
	private static async ValueTask SendUnwrappedScopeLineAsync(DriverContext context, string line, CancellationToken cancellationToken)
	{
		string reply = await SendAsync(context, line, cancellationToken).ConfigureAwait(false);
		if (RejectionRegex().IsMatch(reply))
		{
			throw new DeviceModeException($"{SCOPE_NOT_CONFIRMED_MESSAGE} It rejected the line '{line}'.");
		}
	}

	/// <summary>Finds the console output mode in the configuration of the console.</summary>
	/// <param name="reply">The text the device printed, with its prompt.</param>
	/// <returns><c>more</c> or <c>standard</c> from the first statement that qualifies, or <see langword="null"/> when no row does.</returns>
	private static string? ModeOfSetStatement(string reply)
	{
		foreach (string line in reply.Split('\n'))
		{
			ReadOnlySpan<char> row = TrimRowEnd(line);
			ReadOnlySpan<char> statement = row.TrimStart(ROW_PADDING);

			// The device indents the statement inside its block, so the same words at the start of a row are not the setting.
			if (statement.Length < row.Length
				&& statement.StartsWith(SET_OUTPUT_COMMAND, StringComparison.Ordinal)
				&& ParseMode(statement[SET_OUTPUT_COMMAND.Length..].TrimStart(ROW_PADDING)) is { } mode)
			{
				return mode;
			}
		}

		return null;
	}

	/// <summary>Takes the end off a row, so that only its content is judged.</summary>
	/// <param name="line">One row of the reply, cut at the line feeds.</param>
	/// <returns>The row without what follows its content.</returns>
	private static ReadOnlySpan<char> TrimRowEnd(string line) => line.AsSpan().TrimEnd(ROW_END);

	/// <summary>Reads a console output mode from the text that stands in the value position of a row.</summary>
	/// <param name="value">The value, without padding on either side.</param>
	/// <returns><see cref="OUTPUT_MODE_MORE"/> or <see cref="OUTPUT_MODE_STANDARD"/> when the value names that mode; otherwise <see langword="null"/>.</returns>
	private static string? ParseMode(ReadOnlySpan<char> value) => value switch
	{
		OUTPUT_MODE_MORE => OUTPUT_MODE_MORE,
		OUTPUT_MODE_STANDARD => OUTPUT_MODE_STANDARD,
		_ => null,
	};
}
