// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

// Specification: draft-ietf-secsh-filexfer-02 section 6.4; draft-ietf-secsh-filexfer-13 section 9.3.
// The requests of one file, several at once, taken up in the order of the file.
internal sealed partial class SshSftpFileTransfer
{
	private async Task ReceiveAsync(ReadOnlyMemory<byte> handle, Stream destination, Meter meter, long? limit, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Queue<(long Offset, SshSftpPendingRequest Read)> outstanding = new();
		int length = _settings.RequestLength;
		long next = meter.Confirmed;
		int empty = 0;

		try
		{
			while (true)
			{
				// Past the size the server gave nothing is expected, but a file can grow: one request finds out.
				while (outstanding.Count < _settings.MaximumOutstandingRequests && (outstanding.Count == 0 || meter.Total is null || next < meter.Total))
				{
					outstanding.Enqueue((next, await ReadAsync(handle, next, length, stop.Token).ConfigureAwait(false)));
					next += length;
				}

				(long offset, SshSftpPendingRequest pending) = outstanding.Dequeue();

				// Fewer bytes than asked are not the end: the rest of the piece comes before what follows it.
				for (int filled = 0; filled < length;)
				{
					SshSftpIdentifiedMessage reply = await pending.Reply.ConfigureAwait(false);

					if (reply is SshSftpStatusMessage status)
					{
						if (status.Code == SshSftpStatusCode.Eof)
						{
							return;
						}

						throw SshSftpReplies.Failed(status);
					}

					SshSftpDataMessage piece = (SshSftpDataMessage)reply;

					if (!piece.Data.IsEmpty)
					{
						empty = 0;

						// A server can give a smaller size than it sends, or none.
						if (offset + filled + piece.Data.Length > limit)
						{
							throw meter.Failed(TOO_LONG);
						}

						await destination.WriteAsync(piece.Data, cancellationToken).ConfigureAwait(false);
						filled += piece.Data.Length;
						meter.Advance(offset + filled);
					}
					else if (!piece.EndOfFile && ++empty >= _settings.EmptyReplyLimit)
					{
						throw new SshSftpException("The server keeps answering a read with no data and no end of the file.");
					}

					if (piece.EndOfFile)
					{
						return;
					}

					if (filled < length)
					{
						pending = await ReadAsync(handle, offset + filled, length - filled, stop.Token).ConfigureAwait(false);
					}
				}
			}
		}
		finally
		{
			// What was not sent stays unsent.
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}

	private ValueTask<SshSftpPendingRequest> ReadAsync(ReadOnlyMemory<byte> handle, long offset, int length, CancellationToken cancellationToken) =>
		PostAsync(new SshSftpReadMessage(0, handle, (ulong)offset, (uint)length), cancellationToken);

	private async Task SendAsync(ReadOnlyMemory<byte> handle, Stream source, Meter meter, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Queue<(long End, SshSftpPendingRequest Write)> outstanding = new();

		// Each request is turned into its packet before the next piece is read into the same memory.
		byte[] piece = new byte[_settings.RequestLength];
		long position = meter.Confirmed;

		async ValueTask ConfirmOldestAsync()
		{
			(long end, SshSftpPendingRequest write) = outstanding.Dequeue();
			await SshSftpReplies.ConfirmAsync(write).ConfigureAwait(false);
			meter.Advance(end);
		}

		try
		{
			int read;

			while ((read = await source.ReadAtLeastAsync(piece, piece.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (outstanding.Count == _settings.MaximumOutstandingRequests)
				{
					await ConfirmOldestAsync().ConfigureAwait(false);
				}

				SshSftpWriteMessage write = new(0, handle, (ulong)position, piece.AsMemory(0, read));
				SshSftpPendingRequest pending = await PostAsync(write, stop.Token).ConfigureAwait(false);
				position += read;
				outstanding.Enqueue((position, pending));
			}

			while (outstanding.Count > 0)
			{
				await ConfirmOldestAsync().ConfigureAwait(false);
			}
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}
}
