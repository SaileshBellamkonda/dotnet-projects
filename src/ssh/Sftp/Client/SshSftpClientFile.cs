// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>A file the server opened for this client.</summary>
/// <remarks>
/// <para>
/// A read or a write longer than one request is split, with several requests outstanding. The requests of one call are
/// all sent before those of a later call. After the file is closed no request names its handle.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.4; draft-ietf-secsh-filexfer-13 section 8.8.
/// </para>
/// </remarks>
internal sealed class SshSftpClientFile(
	SshSftpSession session,
	ReadOnlyMemory<byte> handle,
	SshSftpClientOptions settings,
	SshSftpServerFeatures features,
	SshSftpClient client,
	string path) : ISshSftpFile
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The client that opened the file owns the session.")]
	private readonly SshSftpSession _session = session;
	private readonly ReadOnlyMemory<byte> _handle = handle;
	private readonly SshSftpServerFeatures _features = features;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The client that opened the file is owned by whoever made it, not by the file.")]
	private readonly SshSftpClient _client = client;
	private readonly string _path = path;
	private readonly int _requestLength = settings.RequestLength;
	private readonly int _window = settings.MaximumOutstandingRequests;
	private readonly int _emptyReplyLimit = settings.EmptyReplyLimit;
	private readonly Lock _gate = new();
	private Task _turn = Task.CompletedTask;
	private volatile bool _closed;
	private volatile bool _written;
	private int _disposed;

	/// <inheritdoc/>
	public async ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ThrowIfClosed();
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, long.MaxValue - buffer.Length);
		cancellationToken.ThrowIfCancellationRequested();

		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Queue<(Task<int> Read, int Asked)> outstanding = new();
		int total = 0;
		bool ended = false;

		async ValueTask TakeOldestAsync()
		{
			(Task<int> read, int asked) = outstanding.Dequeue();
			int count = await read.ConfigureAwait(false);

			// Only what follows on from the start counts: a file can grow between two requests.
			if (!ended)
			{
				total += count;
				ended = count < asked;
			}
		}

		TaskCompletionSource turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task previous = TakeTurn(turn);

		try
		{
			try
			{
				await previous.WaitAsync(stop.Token).ConfigureAwait(false);

				// The position moves by what each part takes, which cannot run past the end of the buffer.
				for (int position = 0; position < buffer.Length && !ended;)
				{
					if (outstanding.Count == _window)
					{
						await TakeOldestAsync().ConfigureAwait(false);
					}

					if (ended)
					{
						break;
					}

					Memory<byte> part = buffer.Slice(position, Math.Min(_requestLength, buffer.Length - position));
					SshSftpPendingRequest first = await PostReadAsync(offset + position, part.Length, stop.Token).ConfigureAwait(false);
					outstanding.Enqueue((FillAsync(first, offset + position, part, stop.Token), part.Length));
					position += part.Length;
				}
			}
			finally
			{
				PassTurn(previous, turn);
			}

			while (outstanding.Count > 0)
			{
				await TakeOldestAsync().ConfigureAwait(false);
			}

			return total;
		}
		finally
		{
			// The buffer is the caller's again when this returns, so nothing may still be writing into it.
			if (outstanding.Count > 0)
			{
				await stop.CancelAsync().ConfigureAwait(false);
				await Task.WhenAll(outstanding.Select(static entry => (Task)entry.Read)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ThrowIfClosed();
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, long.MaxValue - data.Length);
		cancellationToken.ThrowIfCancellationRequested();

		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Queue<SshSftpPendingRequest> outstanding = new();
		TaskCompletionSource turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task previous = TakeTurn(turn);

		try
		{
			try
			{
				await previous.WaitAsync(stop.Token).ConfigureAwait(false);

				for (int position = 0; position < data.Length;)
				{
					if (outstanding.Count == _window)
					{
						await SshSftpReplies.ConfirmAsync(outstanding.Dequeue()).ConfigureAwait(false);
					}

					ReadOnlyMemory<byte> part = data.Slice(position, Math.Min(_requestLength, data.Length - position));
					_written = true;
					outstanding.Enqueue(await PostAsync(new SshSftpWriteMessage(0, _handle, (ulong)(offset + position), part), stop.Token).ConfigureAwait(false));
					position += part.Length;
				}
			}
			finally
			{
				PassTurn(previous, turn);
			}

			while (outstanding.Count > 0)
			{
				await SshSftpReplies.ConfirmAsync(outstanding.Dequeue()).ConfigureAwait(false);
			}
		}
		finally
		{
			// After a failure what was not sent yet stays unsent.
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) => AskInTurnAsync(
		SshSftpClientOperation.ReadAttributes,
		new SshSftpHandleMessage(0, SshSftpPacketTypes.FSTAT, _handle),
		static async pending => (await SshSftpReplies.ValueAsync<SshSftpAttributesMessage>(pending).ConfigureAwait(false)).Attributes,
		cancellationToken);

	/// <inheritdoc/>
	public async ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attributes);
		_ = await AskInTurnAsync(
			SshSftpClientOperation.SetAttributes,
			new SshSftpHandleAttributesMessage(0, _handle, attributes),
			ConfirmedAsync,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default)
	{
		SshSftpLockModes all = SshSftpLockModes.Read | SshSftpLockModes.Write | SshSftpLockModes.Delete | SshSftpLockModes.Advisory;

		if (modes == SshSftpLockModes.None || (modes & ~all) != 0)
		{
			throw new ArgumentOutOfRangeException(nameof(modes), modes, "A lock names what it keeps others from.");
		}

		return ChangeLockAsync(offset, length, modes, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
		ChangeLockAsync(offset, length, SshSftpLockModes.None, cancellationToken);

	/// <summary>Closes the handle.</summary>
	/// <remarks>
	/// <para>
	/// It waits a limited time for the server. A close that the server reports as failed throws when the file was written,
	/// since data can then be lost.
	/// </para>
	/// </remarks>
	/// <returns>A <see cref="ValueTask"/> that completes when the file is closed.</returns>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		_closed = true;
		SshSftpStatusMessage? status = await _session.CloseReplyAsync(_session.PostClose(_handle)).ConfigureAwait(false);

		if (!_written)
		{
			return;
		}

		if (status is null)
		{
			throw new SshSftpException("The server did not confirm that the file was closed, so what was written may be lost.")
			{
				Status = SshSftpStatusCode.ConnectionLost,
			};
		}

		if (status.Code != SshSftpStatusCode.Ok)
		{
			throw SshSftpReplies.Failed(status);
		}
	}

	public void ThrowIfClosed() => ObjectDisposedException.ThrowIf(_closed, typeof(ISshSftpFile));

	/// <summary>Sends one read of a text file, whose reply stays wanted when the caller stops waiting for it.</summary>
	public ValueTask<SshSftpPendingRequest> PostSequentialReadAsync(long position, CancellationToken cancellationToken) => _session.PostAsync(
		new SshSftpReadMessage(0, _handle, (ulong)position, (uint)_requestLength),
		abandoned: null,
		ThrowIfClosed,
		cancellationToken,
		keepReply: true);

	private async ValueTask ChangeLockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken)
	{
		ThrowIfClosed();
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegative(length);
		_features.CheckLock(modes);
		SshSftpLockMessage request = new(0, _handle, (ulong)offset, (ulong)length, modes);
		_ = await AskInTurnAsync(
			modes == SshSftpLockModes.None ? SshSftpClientOperation.Unlock : SshSftpClientOperation.Lock,
			request,
			ConfirmedAsync,
			cancellationToken).ConfigureAwait(false);
	}

	private ValueTask<SshSftpPendingRequest> PostAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken) =>
		_session.PostAsync(request, abandoned: null, ThrowIfClosed, cancellationToken);

	private ValueTask<SshSftpPendingRequest> PostReadAsync(long offset, int length, CancellationToken cancellationToken) =>
		PostAsync(new SshSftpReadMessage(0, _handle, (ulong)offset, (uint)length), cancellationToken);

	private static async ValueTask<bool> ConfirmedAsync(SshSftpPendingRequest pending)
	{
		await SshSftpReplies.ConfirmAsync(pending).ConfigureAwait(false);

		return true;
	}

	// The middleware are asked in the turn of the call, so that what is called later is not sent while they decide.
	private async ValueTask<T> AskInTurnAsync<T>(
		SshSftpClientOperation operation,
		SshSftpIdentifiedMessage request,
		Func<SshSftpPendingRequest, ValueTask<T>> answer,
		CancellationToken cancellationToken = default)
	{
		ThrowIfClosed();
		TaskCompletionSource turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task previous = TakeTurn(turn);
		bool passed = false;

		void Pass()
		{
			if (!passed)
			{
				passed = true;
				PassTurn(previous, turn);
			}
		}

		try
		{
			await previous.WaitAsync(cancellationToken).ConfigureAwait(false);

			return await _client.AskAsync(
				operation,
				_path,
				async token =>
				{
					SshSftpPendingRequest pending = await PostAsync(request, token).ConfigureAwait(false);
					Pass();

					return await answer(pending).ConfigureAwait(false);
				},
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Pass();
		}
	}

	// Asks until the part is full or the file ends: fewer bytes than asked are not the end.
	private async Task<int> FillAsync(SshSftpPendingRequest pending, long offset, Memory<byte> part, CancellationToken cancellationToken)
	{
		int total = 0;
		int empty = 0;

		while (true)
		{
			SshSftpIdentifiedMessage reply = await pending.Reply.ConfigureAwait(false);

			if (reply is SshSftpStatusMessage status)
			{
				return status.Code == SshSftpStatusCode.Eof ? total : throw SshSftpReplies.Failed(status);
			}

			SshSftpDataMessage piece = (SshSftpDataMessage)reply;
			ReadOnlyMemory<byte> data = piece.Data;
			data.CopyTo(part[total..]);
			total += data.Length;
			empty = data.IsEmpty ? empty + 1 : 0;

			if (total == part.Length || piece.EndOfFile)
			{
				return total;
			}

			if (empty >= _emptyReplyLimit)
			{
				throw new SshSftpException("The server keeps answering a read with no data and no end of the file.");
			}

			pending = await PostReadAsync(offset + total, part.Length - total, cancellationToken).ConfigureAwait(false);
		}
	}

	private Task TakeTurn(TaskCompletionSource turn)
	{
		lock (_gate)
		{
			Task previous = _turn;
			_turn = turn.Task;

			return previous;
		}
	}

	// The next call goes once those before this one have sent, also when this one gave up while waiting for them.
	private static void PassTurn(Task previous, TaskCompletionSource turn) => _ = previous.ContinueWith(
		static (_, state) => ((TaskCompletionSource)state!).SetResult(),
		turn,
		CancellationToken.None,
		TaskContinuationOptions.ExecuteSynchronously,
		TaskScheduler.Default);
}
