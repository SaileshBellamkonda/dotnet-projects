// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A transport that can hold an operation in flight: it holds a write, or, while the gate is closed, a read that waits for text or cancellation instead of letting fake time pass.
/// </summary>
/// <remarks>
/// <para>
/// With the gate open it behaves like the scripted transport: a write is echoed and answered with the prompt, and a wait with nothing to read advances the fake clock by the
/// timeout and reports that nothing came, so a session opens without a wall-clock wait. With the gate closed a write is recorded and nothing answers it.
/// A test holds an operation in flight either by holding the writes (<see cref="HoldWrites"/>), which keeps a command from reaching the device, or by closing the gate
/// (<see cref="Block"/>), which keeps a read from ending; it then releases the operation, cancels it, or advances the fake clock.
/// </para>
/// </remarks>
internal sealed class GatedTransport : IDeviceTransport
{
	private readonly ManualTimeProvider _time;

	private readonly string _prompt;

	private readonly Lock _sync = new();

	private readonly StringBuilder _buffer = new();

	private readonly List<string> _writes = [];

	private TaskCompletionSource _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private TaskCompletionSource _writeGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private bool _writesHeld;

	private int _heldWriteCount;

	private bool _gated;

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="GatedTransport"/> class.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="prompt">The prompt the device prints; it is also the text printed before the session connected.</param>
	internal GatedTransport(ManualTimeProvider time, string prompt)
	{
		_time = time;
		_prompt = prompt;
		_buffer.Append(prompt);
	}

	/// <summary>Gets every string written to the device, in order.</summary>
	internal IReadOnlyList<string> Writes
	{
		get
		{
			lock (_sync)
			{
				return [.. _writes];
			}
		}
	}

	/// <summary>Gets how many writes are waiting for <see cref="ReleaseWrites"/>.</summary>
	internal int HeldWriteCount
	{
		get
		{
			lock (_sync)
			{
				return _heldWriteCount;
			}
		}
	}

	/// <summary>Gets a value indicating whether the session disposed the transport.</summary>
	internal bool Disposed
	{
		get
		{
			lock (_sync)
			{
				return _disposed;
			}
		}
	}

	/// <inheritdoc/>
	public bool IsAlive => !Disposed;

	/// <summary>Holds writes: a write waits until <see cref="ReleaseWrites"/> or until its token is cancelled, and nothing is recorded meanwhile.</summary>
	internal void HoldWrites()
	{
		lock (_sync)
		{
			_writesHeld = true;
			_writeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}

	/// <summary>Lets the held writes through.</summary>
	internal void ReleaseWrites()
	{
		TaskCompletionSource gate;
		lock (_sync)
		{
			_writesHeld = false;
			gate = _writeGate;
		}

		_ = gate.TrySetResult();
	}

	/// <summary>Closes the gate: a wait with nothing to read now waits for text or cancellation.</summary>
	internal void Block()
	{
		lock (_sync)
		{
			_gated = true;
		}
	}

	/// <summary>Opens the gate again and wakes a waiting read: from now on the transport answers writes and lets fake time pass.</summary>
	internal void Release()
	{
		TaskCompletionSource signal;
		lock (_sync)
		{
			_gated = false;
			signal = _signal;
			_signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		_ = signal.TrySetResult();
	}

	/// <summary>Makes text readable and wakes a waiting read.</summary>
	/// <param name="text">The raw text.</param>
	internal void Emit(string text)
	{
		TaskCompletionSource signal;
		lock (_sync)
		{
			_buffer.Append(text);
			signal = _signal;
			_signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		_ = signal.TrySetResult();
	}

	/// <inheritdoc/>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		Task? held = null;
		lock (_sync)
		{
			if (_writesHeld)
			{
				held = _writeGate.Task;
				_heldWriteCount++;
			}
		}

		if (held is not null)
		{
			try
			{
				await held.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				lock (_sync)
				{
					_heldWriteCount--;
				}
			}
		}

		lock (_sync)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			_writes.Add(data);
			if (!_gated)
			{
				_ = _buffer.Append(data.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal)).Append(_prompt);
			}
		}
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		lock (_sync)
		{
			string text = _buffer.ToString();
			_ = _buffer.Clear();
			return text;
		}
	}

	/// <inheritdoc/>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		Task wait;
		lock (_sync)
		{
			if (_buffer.Length > 0)
			{
				return true;
			}

			if (_disposed)
			{
				return false;
			}

			if (timeout == TimeSpan.Zero)
			{
				return false;
			}

			if (!_gated)
			{
				_time.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
				return false;
			}

			wait = _signal.Task;
		}

		await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
		return true;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		lock (_sync)
		{
			_disposed = true;
		}

		return ValueTask.CompletedTask;
	}
}
