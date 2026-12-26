// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>One end of a forwarded connection carried over the channel to the process of an account.</summary>
/// <remarks>
/// <para>
/// Both ends are this class. What is read was sent by the other side, and what is written is sent to it, in blocks of at
/// most <see cref="SshUserLink.BLOCK"/> bytes and at most <see cref="SshUserLink.WINDOW"/> of them unread, so that a
/// connection that is not read holds up no other one. More than that, or credit that was not used, is a violation.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for; the link is its owner's.")]
internal sealed class SshUserStreamEnd(SshUserLink link, uint id) : Stream
{
	// Bounded by the window: Receive refuses more.
	private readonly Channel<byte[]> _inbound = System.Threading.Channels.Channel.CreateUnbounded<byte[]>();
	private readonly SemaphoreSlim _credit = new(SshUserLink.WINDOW, SshUserLink.WINDOW);
	private readonly CancellationTokenSource _gone = new();
	private byte[] _current = [];
	private int _taken;
	private int _queued;
	private int _ended;
	private int _disposedEnd;

	public override bool CanRead => true;

	public override bool CanWrite => true;

	public override bool CanSeek => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <summary>Takes a frame of this connection that the other side sent.</summary>
	/// <exception cref="IOException">Thrown when it is not as written.</exception>
	public void Receive(SshUserFrame kind, byte[] fields)
	{
		switch (kind)
		{
			case SshUserFrame.StreamData:
				if (fields.Length is 0 or > SshUserLink.BLOCK || Interlocked.Increment(ref _queued) > SshUserLink.WINDOW)
				{
					throw SshUserLink.Malformed();
				}

				_ = _inbound.Writer.TryWrite(fields);

				break;
			case SshUserFrame.StreamEnd:
				_ = _inbound.Writer.TryComplete();

				break;
			case SshUserFrame.StreamCredit:
				try
				{
					_ = _credit.Release();
				}
				catch (SemaphoreFullException)
				{
					throw SshUserLink.Malformed();
				}

				break;
			default:
				throw SshUserLink.Malformed();
		}
	}

	/// <summary>Ends both directions: nothing more arrives and nothing more can be sent.</summary>
	public void Fail()
	{
		_ = _inbound.Writer.TryComplete(new IOException("The forwarded connection is gone."));
		_gone.Cancel();
	}

	/// <summary>Ends what comes from the other side once what has arrived is read.</summary>
	public void CompleteReads() => _ = _inbound.Writer.TryComplete();

	/// <summary>Says that nothing more will be written.</summary>
	public async ValueTask CompleteWritesAsync()
	{
		if (Interlocked.Exchange(ref _ended, 1) == 0)
		{
			await SendAsync(SshUserFrame.StreamEnd).ConfigureAwait(false);
		}
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (_taken == _current.Length)
		{
			if (!await _inbound.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				return 0;
			}

			if (_inbound.Reader.TryRead(out byte[]? next))
			{
				_current = next;
				_taken = 0;
			}
		}

		int count = Math.Min(buffer.Length, _current.Length - _taken);
		_current.AsMemory(_taken, count).CopyTo(buffer);
		_taken += count;

		if (_taken == _current.Length)
		{
			_ = Interlocked.Decrement(ref _queued);
			await SendAsync(SshUserFrame.StreamCredit).ConfigureAwait(false);
		}

		return count;
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _gone.Token);

		while (!buffer.IsEmpty)
		{
			int count = Math.Min(buffer.Length, SshUserLink.BLOCK);

			try
			{
				await _credit.WaitAsync(either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new IOException("The forwarded connection is gone.");
			}

			await link.SendDataAsync(SshUserFrame.StreamData, id, buffer.Span[..count]).ConfigureAwait(false);
			buffer = buffer[count..];
		}
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing && Interlocked.Exchange(ref _disposedEnd, 1) == 0)
		{
			Fail();
		}

		base.Dispose(disposing);
	}

	private async ValueTask SendAsync(SshUserFrame kind)
	{
		try
		{
			await link.SendAsync(kind, id).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// The other side is gone: there is nothing to tell it.
		}
	}
}
