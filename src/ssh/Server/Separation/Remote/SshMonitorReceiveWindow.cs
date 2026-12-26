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
/// more. Adding never waits, so that whoever reads the channel is never held up by one stream. One reader at a time.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="size">The bytes that may be on their way, which both ends agree on.</param>
internal sealed class SshMonitorReceiveWindow(int size) : IDisposable
{
	private readonly Lock _gate = new();
	private readonly Queue<byte[]> _held = new();
	private TaskCompletionSource? _changed;
	private int _offset;

	// Bytes that arrived and for which no credit went back.
	private int _outstanding;

	// Of those, the bytes that were read.
	private int _read;
	private bool _completed;
	private bool _disposed;

	/// <summary>Takes data that arrived.</summary>
	/// <param name="data">The data, which the window owns from now on and erases.</param>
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
				_held.Enqueue(data);
				Wake();
			}

			return true;
		}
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

				if (_held.TryPeek(out byte[]? head))
				{
					int count = Math.Min(head.Length - _offset, buffer.Length);
					head.AsSpan(_offset, count).CopyTo(buffer.Span);
					_offset += count;
					_read += count;

					if (_offset == head.Length)
					{
						CryptographicOperations.ZeroMemory(_held.Dequeue());
						_offset = 0;
					}

					return count;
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
			if (_read < Math.Max(1, size / 2))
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

			while (_held.TryDequeue(out byte[]? data))
			{
				CryptographicOperations.ZeroMemory(data);
			}

			Wake();
		}
	}

	private void Wake()
	{
		_ = _changed?.TrySetResult();
		_changed = null;
	}
}
