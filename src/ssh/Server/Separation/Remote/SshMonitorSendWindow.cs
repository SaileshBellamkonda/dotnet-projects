// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>How much data of one stream may still be sent to the other end of the monitor channel.</summary>
/// <remarks>
/// <para>
/// Each byte sent takes credit, and only the other end gives it back, so the other end never holds more than
/// the size of the window.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="size">The bytes that may be on their way, which both ends agree on.</param>
internal sealed class SshMonitorSendWindow(int size)
{
	private readonly Lock _gate = new();
	private readonly int _size = size;
	private TaskCompletionSource? _changed;
	private int _left = size;
	private bool _closed;

	/// <summary>Takes credit for data about to be sent, waiting while there is none.</summary>
	/// <param name="wanted">The bytes there are to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the bytes one data message may now carry, at least one and at most
	/// <paramref name="wanted"/>.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="wanted"/> is not positive.</exception>
	/// <exception cref="IOException">Thrown when the stream is closed.</exception>
	public async ValueTask<int> TakeAsync(int wanted, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(wanted);

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_closed)
				{
					throw new IOException("The stream is closed.");
				}

				if (_left > 0)
				{
					int taken = Math.Min(Math.Min(wanted, _left), SshMonitorMaximum.DATA);
					_left -= taken;

					return taken;
				}

				_changed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Waits until the other end has given back the credit for all that was sent.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once nothing is on its way.</returns>
	/// <exception cref="IOException">Thrown when the stream is closed first.</exception>
	public async ValueTask WaitAllGrantedAsync(CancellationToken cancellationToken = default)
	{
		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_left == _size)
				{
					return;
				}

				if (_closed)
				{
					throw new IOException("The stream is closed.");
				}

				_changed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Takes back credit the other end gave.</summary>
	/// <param name="bytes">The bytes the other end has dealt with.</param>
	/// <returns><see langword="false"/> when it gives more than was sent, or nothing.</returns>
	public bool Grant(uint bytes)
	{
		lock (_gate)
		{
			// Credit for a stream that is closed changes nothing.
			if (_closed)
			{
				return true;
			}

			if (bytes == 0 || bytes > (uint)(_size - _left))
			{
				return false;
			}

			_left += (int)bytes;
			Wake();

			return true;
		}
	}

	/// <summary>Ends the stream: nothing more is sent and whoever waits for credit fails.</summary>
	public void Close()
	{
		lock (_gate)
		{
			_closed = true;
			Wake();
		}
	}

	private void Wake()
	{
		_ = _changed?.TrySetResult();
		_changed = null;
	}
}
