// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>A file opened as text, whose line ends are converted.</summary>
/// <remarks>
/// <para>
/// The server does not use the offsets of a text file, so reads follow one another and writes follow one another, and the
/// offsets of the calls are not used. A read asks for one piece at a time: with more outstanding, a piece that came short
/// could not be completed in its place. A reply that a cancelled read no longer waits for is kept for the next read, since
/// the server has moved on past it.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-04 sections 4.3 and 6.3; draft-ietf-secsh-filexfer-13 sections 5.3 and 8.1.
/// </para>
/// </remarks>
internal sealed class SshSftpTextFile : ISshSftpFile
{
	private readonly SshSftpClientFile _file;
	private readonly SshSftpSession _session;
	private readonly SshSftpNewlineConverter _incoming;
	private readonly SshSftpNewlineConverter _outgoing;
	private readonly int _emptyReplyLimit;

	// Not disposed: they have no handle to free, and a call can still be waiting when the file is closed.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call can give it back after the file was closed.")]
	private readonly SemaphoreSlim _reading = new(1, 1);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call can give it back after the file was closed.")]
	private readonly SemaphoreSlim _writing = new(1, 1);

	// Converted text; what was already given out stays at the front until it outweighs what was not.
	private ArrayBufferWriter<byte> _ready = new();
	private int _given;
	private SshSftpPendingRequest? _asked;
	private long _readPosition;
	private long _writePosition;
	private int _disposed;

	public SshSftpTextFile(SshSftpClientFile file, SshSftpSession session, ReadOnlyMemory<byte> serverNewline, int emptyReplyLimit)
	{
		ReadOnlyMemory<byte> local = System.Text.Encoding.UTF8.GetBytes(Environment.NewLine);
		_file = file;
		_session = session;
		_incoming = new SshSftpNewlineConverter(serverNewline, local);
		_outgoing = new SshSftpNewlineConverter(local, serverNewline);
		_emptyReplyLimit = emptyReplyLimit;
	}

	/// <inheritdoc/>
	public async ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		_file.ThrowIfClosed();
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		cancellationToken.ThrowIfCancellationRequested();

		if (buffer.IsEmpty)
		{
			return 0;
		}

		await _reading.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			await FillAsync(buffer.Length, cancellationToken).ConfigureAwait(false);
			int count = Math.Min(buffer.Length, _ready.WrittenCount - _given);
			_ready.WrittenSpan.Slice(_given, count).CopyTo(buffer.Span);
			_given += count;

			// Dropping only then copies each byte once on the way, however small the reads are.
			if (_given >= _ready.WrittenCount - _given)
			{
				ArrayBufferWriter<byte> rest = new();
				rest.Write(_ready.WrittenSpan[_given..]);
				_ready = rest;
				_given = 0;
			}

			return count;
		}
		finally
		{
			_ = _reading.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		_file.ThrowIfClosed();
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		cancellationToken.ThrowIfCancellationRequested();
		await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ArrayBufferWriter<byte> converted = new();
			_outgoing.Convert(data.Span, converted);
			await SendAsync(converted.WrittenMemory, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _writing.Release();
		}
	}

	/// <inheritdoc/>
	public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) => _file.GetAttributesAsync(cancellationToken);

	/// <inheritdoc/>
	public ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		_file.SetAttributesAsync(attributes, cancellationToken);

	/// <inheritdoc/>
	public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default) =>
		_file.LockAsync(offset, length, modes, cancellationToken);

	/// <inheritdoc/>
	public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
		_file.UnlockAsync(offset, length, cancellationToken);

	/// <summary>Sends what a write held back and closes the handle.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the file is closed.</returns>
	/// <exception cref="SshSftpException">Thrown when what was written did not reach the file.</exception>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		try
		{
			if (_outgoing.HasHeld)
			{
				await SendHeldAsync().ConfigureAwait(false);
			}
		}
		finally
		{
			await _file.DisposeAsync().ConfigureAwait(false);
		}
	}

	private async ValueTask SendHeldAsync()
	{
		using CancellationTokenSource deadline = _session.CloseDeadline();

		try
		{
			await _writing.WaitAsync(deadline.Token).ConfigureAwait(false);

			try
			{
				ArrayBufferWriter<byte> held = new();
				_outgoing.Flush(held);
				await SendAsync(held.WrittenMemory, deadline.Token).ConfigureAwait(false);
			}
			finally
			{
				_ = _writing.Release();
			}
		}
		catch (OperationCanceledException failure)
		{
			throw new SshSftpException("The last bytes of the text were not written in time.", failure);
		}
	}

	private async ValueTask SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		if (data.IsEmpty)
		{
			return;
		}

		await _file.WriteAsync(_writePosition, data, cancellationToken).ConfigureAwait(false);
		_writePosition += data.Length;
	}

	// Reads until the converted text covers what is wanted or the file ends.
	private async ValueTask FillAsync(int wanted, CancellationToken cancellationToken)
	{
		int empty = 0;

		while (_ready.WrittenCount - _given < wanted)
		{
			_asked ??= await _file.PostSequentialReadAsync(_readPosition, cancellationToken).ConfigureAwait(false);
			SshSftpIdentifiedMessage reply = await _asked.Reply.WaitAsync(cancellationToken).ConfigureAwait(false);
			_asked = null;

			if (reply is SshSftpStatusMessage status)
			{
				if (status.Code != SshSftpStatusCode.Eof)
				{
					throw SshSftpReplies.Failed(status);
				}

				_incoming.Flush(_ready);

				return;
			}

			SshSftpDataMessage data = (SshSftpDataMessage)reply;
			_readPosition += data.Data.Length;
			_incoming.Convert(data.Data.Span, _ready);

			if (data.EndOfFile)
			{
				_incoming.Flush(_ready);

				return;
			}

			empty = data.Data.IsEmpty ? empty + 1 : 0;

			if (empty >= _emptyReplyLimit)
			{
				throw new SshSftpException("The server keeps answering a read with no data and no end of the file.");
			}
		}
	}
}
