// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Writes text to the device.</summary>
	/// <param name="data">The text to send, exactly as it is; no line terminator is added.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the data has been written.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closing or closed.</exception>
	/// <exception cref="InvalidOperationException">Another operation, or another raw call, is running: a session runs one at a time.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the text (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was written.</exception>
	/// <remarks>
	/// <para>
	/// This is raw access to the channel: the text is not checked, and the session cannot tell where the shell is afterwards. Use <see cref="SendCommandAsync"/> for commands. The text goes to the transport as it is; a transport that ends
	/// lines in its own way on the wire does that to this text too (the Telnet transport writes every line feed that has no carriage return before it as a carriage return and a line feed), so a bare line feed may not reach the device.
	/// </para>
	/// <para>
	/// A raw call is an operation like the others: it runs only while the session is idle, nothing else runs beside it, and a close that starts meanwhile waits for it and cancels it when the wait runs out
	/// (see <see cref="DisposeAsync"/>). Unlike the other operations it never judges the session: a failure of a raw call does not mark the shell as not known, and does not abort the transport.
	/// </para>
	/// <para>
	/// On a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) the lines written that the rules mask are remembered for their echo, and the next reply of the session is masked whole, because what the device prints for a raw write is part of it.
	/// </para>
	/// <para>
	/// A raw write may change the device, whatever it holds: a failure of the write, and of a raw read that follows it before the next other operation of the session, is not retriable (<see cref="NetTillerException.IsRetriable"/>).
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async Task WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		ThrowIfDisposed();

		_state.Begin();
		try
		{
			// A close that finds this call running after its wait cancels it through the token of the session, besides the token of the caller.
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);

			// A refusal by the gate is a clean one: nothing was written, and (as for every raw call) the shell state is not judged.
			await AdmitAsync(WriteKind.Raw, data, linked.Token).ConfigureAwait(false);

			// What a raw write makes the device print is read by no raw read of a session that redacts, so it is part of the next reply: that one is masked, and the lines written are remembered for their echo.
			if (_context.OutputRedaction is not null)
			{
				_context.NoteSentLines(data.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
				_context.LeaveReplyOpen();
			}

			// A raw write is whatever the caller makes of it: it counts as a change whatever it holds, and from here on a failure is not retriable.
			bool writes = data.Length > 0;
			if (writes)
			{
				Volatile.Write(ref _changesSent, 1);
				_context.NoteRawWrite();
			}

			try
			{
				await _context.WriteRawAsync(data, WriteOrigin.Caller, linked.Token).ConfigureAwait(false);
			}
			catch (NetTillerException failure) when (writes)
			{
				failure.MarkAfterChange();
				throw;
			}
		}
		finally
		{
			_state.End();
		}
	}

	/// <summary>The message of the refusal of a raw read on a session whose output is redacted; nothing of the device is part of it.</summary>
	internal const string RAW_READ_REFUSED_MESSAGE =
		"The raw read of the session is not available while the output is redacted (NetTillerOptions.RedactCommandOutput): a raw read can end in the middle of a line or of a block, which no line rule can redact.";

	/// <summary>Gets device text as the session hands it to its caller.</summary>
	/// <param name="text">The text as the device printed it.</param>
	/// <returns><paramref name="text"/> itself when the session does not redact its output, otherwise the redacted text.</returns>
	internal string Emit(string text) => _context.Emit(text);

	/// <summary>Gets whether the device text that the session hands to its caller is redacted.</summary>
	/// <value><see langword="true"/> for a session of a credential domain that redacts command output.</value>
	internal bool RedactsOutput => _context.OutputRedaction is not null;

	/// <summary>Gets whether the device may still owe the rest of a reply that the caller was not given whole.</summary>
	/// <value>Never <see langword="true"/> for a session that does not redact its output.</value>
	internal bool IsReplyOpen => _context.ReplyOpen;

	/// <summary>Gets the number of sent lines that the session remembers to mask their echo.</summary>
	/// <value>Zero for a session that does not redact its output, and for a closed one.</value>
	internal int RememberedLineCount => _context.RememberedLineCount;

	/// <summary>Reads the text that is currently available from the device.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the text read, with line feeds normalized and, for a platform that needs it, escape sequences removed; empty when nothing is available.</returns>
	/// <exception cref="ObjectDisposedException">The session is closing or closed.</exception>
	/// <exception cref="InvalidOperationException">Another operation, or another raw call, is running: a session runs one at a time.</exception>
	/// <exception cref="DeviceReadException">The device closed the channel and nothing is left to read.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">More text than <see cref="DeviceConnectionOptions.MaxBufferedOutputLength"/> is waiting.</exception>
	/// <exception cref="DeviceUnsupportedException">The output of the session is redacted
	/// (<see cref="NetTillerOptions.RedactCommandOutput"/>): a raw read can end in the middle of a line, or of a block that
	/// a rule needs whole, which no line rule can redact. Nothing is read and the shell is as it was.</exception>
	/// <remarks>
	/// <para>
	/// A raw call is an operation like the others, with the same rules as <see cref="WriteAsync"/>: it runs only while the session is idle, a running operation or raw call makes it throw
	/// <see cref="InvalidOperationException"/>, and a close that starts meanwhile waits for it and cancels it when the wait runs out.
	/// </para>
	/// <para>A raw read that follows a raw write reads the rest of that exchange, so its failure is not retriable; one that follows no raw write only reads, and keeps the retriability of its type.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async Task<string> ReadAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();
		if (_context.OutputRedaction is not null)
		{
			throw ShellSafe(new DeviceUnsupportedException(RAW_READ_REFUSED_MESSAGE));
		}

		cancellationToken.ThrowIfCancellationRequested();

		_state.Begin();
		try
		{
			// A close that finds this call running after its wait cancels it through the token of the session, besides the token of the caller.
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);

			// What this takes from the channel is not seen by the session: the last prompt it read no longer tells where the shell is.
			_context.ForgetPrompt();

			// A raw read after a raw write is the rest of an exchange that may change the device; a raw read on its own only reads.
			_context.Engine.PatternTimeoutIsRetriable = !_context.RawWritten;
			try
			{
				return await _context.Engine.ReadAvailableAsync(_context.Limit, linked.Token).ConfigureAwait(false);
			}
			catch (NetTillerException failure) when (_context.RawWritten)
			{
				failure.MarkAfterChange();
				throw;
			}
		}
		finally
		{
			_state.End();
		}
	}

	/// <summary>Stops a read that has collected more than its limit.</summary>
	/// <param name="length">The number of characters collected, or that the next step would produce.</param>
	/// <param name="limit">The most characters that may be collected.</param>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none; it must not contain device output.</param>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when <paramref name="length"/> exceeds <paramref name="limit"/>.</exception>
	internal static void EnsureWithinBufferedOutputLimit(long length, int limit, string? note = null) => OutputLimit.EnsureWithin(length, limit, note);

	/// <summary>Gets a command as the session writes it: without the white space and line breaks at its end, followed by one Enter.</summary>
	/// <param name="command">The command; its leading and inner characters are kept.</param>
	/// <returns>The command with the Enter sequence of the session.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	public string AsTypedLine(string command)
	{
		ArgumentNullException.ThrowIfNull(command);

		return command.TrimEnd() + _context.EnterSequence;
	}
}
