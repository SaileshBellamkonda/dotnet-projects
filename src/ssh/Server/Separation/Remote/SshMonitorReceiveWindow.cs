// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>The data of one stream that arrived over the monitor channel and has not been read yet.</summary>
/// <remarks>
/// <para>
/// It holds at most the size of the window. Data beyond it is refused, so that the other end cannot make this one hold
/// more. What arrives is copied into blocks, so that many small messages cost no more than their bytes. Adding never waits, so that whoever reads the channel is never held up by one stream. One reader at a time.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="size">The bytes that may be on their way, which both ends agree on.</param>
/// <param name="eachRead">Whether credit goes back after every read, not only once half the window was read.</param>
internal sealed class SshMonitorReceiveWindow(int size, bool eachRead = false) : IDisposable
{
	private const int BLOCK = 16 * 1024;

	private readonly Lock _gate = new();
	private readonly Queue<Block> _held = new();
	private Block? _last;
	private TaskCompletionSource? _changed;

	// Bytes that arrived and for which no credit went back.
	private int _outstanding;

	// Of those, the bytes that were read.
	private bool _broken;
	private int _read;
	private bool _completed;
	private bool _disposed;

	/// <summary>Takes data that arrived.</summary>
	/// <param name="data">The data, which the window copies and erases.</param>
	/// <returns>
	/// <see langword="false"/> when it is more than the window has room for, or follows the end of the data; the other end
	/// then does not keep to the protocol.
	/// </returns>
	public bool Add(byte[] data)
	{
		ArgumentNullException.ThrowIfNull(data);

		lock (_gate)
		{
			// Data on its way to a stream closed here is dropped, which is no fault of the other end.
			if (_disposed)
			{
				CryptographicOperations.ZeroMemory(data);

				return true;
			}

			if (_completed || data.Length > size - _outstanding)
			{
				CryptographicOperations.ZeroMemory(data);

				return false;
			}

			if (data.Length > 0)
			{
				_outstanding += data.Length;
				Append(data);
				CryptographicOperations.ZeroMemory(data);
				Wake();
			}

			return true;
		}
	}

	/// <summary>Ends the data without an end of file: what was not read is gone, and a read after it fails.</summary>
	public void Break()
	{
		lock (_gate)
		{
			_broken = true;
		}

		Complete();
	}

	/// <summary>Records that no more data comes; what is held can still be read.</summary>
	public void Complete()
	{
		lock (_gate)
		{
			_completed = true;
			Wake();
		}
	}

	/// <summary>Reads data, waiting until there is some or no more comes.</summary>
	/// <param name="buffer">Where the data goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the number of bytes read, or zero at the end of the data and for an
	/// empty <paramref name="buffer"/>.
	/// </returns>
	/// <exception cref="ObjectDisposedException">Thrown when the stream is closed here.</exception>
	public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (true)
		{
			Task changed;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_disposed, this);

				if (buffer.IsEmpty)
				{
					return 0;
				}

				// What arrived, less what was read of it.
				if (_outstanding > _read)
				{
					return Take(buffer.Span);
				}

				if (_broken)
				{
					throw new IOException("The connection of the stream is gone.");
				}

				if (_completed)
				{
					return 0;
				}

				_changed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the credit to give back to the other end, once enough of the window was read.</summary>
	/// <returns>The bytes to grant, or zero while less than half of the window was read.</returns>
	public uint TakeCredit()
	{
		lock (_gate)
		{
			if (_read < (eachRead ? 1 : Math.Max(1, size / 2)))
			{
				return 0;
			}

			uint credit = (uint)_read;
			_outstanding -= _read;
			_read = 0;

			return credit;
		}
	}

	/// <summary>Erases what was not read and fails whoever reads.</summary>
	public void Dispose()
	{
		lock (_gate)
		{
			_disposed = true;

			while (_held.TryDequeue(out Block? block))
			{
				CryptographicOperations.ZeroMemory(block.Bytes);
			}

			_last = null;

			Wake();
		}
	}

	// Fills the last block and as many new ones as the data needs. The caller holds the lock.
	private void Append(ReadOnlySpan<byte> data)
	{
		while (!data.IsEmpty)
		{
			if (_last is not { } last || last.Written == last.Bytes.Length)
			{
				_last = last = new Block(new byte[Math.Min(size, BLOCK)]);
				_held.Enqueue(last);
			}

			int count = Math.Min(last.Bytes.Length - last.Written, data.Length);
			data[..count].CopyTo(last.Bytes.AsSpan(last.Written));
			last.Written += count;
			data = data[count..];
		}
	}

	// Copies out what is held, as far as the buffer goes. The last block is kept, to be filled again. The caller holds the lock.
	private int Take(Span<byte> destination)
	{
		int taken = 0;

		while (taken < destination.Length && _held.TryPeek(out Block? head) && head.Written > head.Read)
		{
			int count = Math.Min(head.Written - head.Read, destination.Length - taken);
			head.Bytes.AsSpan(head.Read, count).CopyTo(destination[taken..]);
			head.Read += count;
			taken += count;

			if (head.Read < head.Written)
			{
				break;
			}

			CryptographicOperations.ZeroMemory(head.Bytes.AsSpan(0, head.Written));

			if (ReferenceEquals(head, _last))
			{
				head.Read = 0;
				head.Written = 0;
			}
			else
			{
				_ = _held.Dequeue();
			}
		}

		_read += taken;

		return taken;
	}

	private void Wake()
	{
		_ = _changed?.TrySetResult();
		_changed = null;
	}

	private sealed class Block(byte[] bytes)
	{
		public byte[] Bytes => bytes;

		public int Written { get; set; }

		public int Read { get; set; }
	}
}
