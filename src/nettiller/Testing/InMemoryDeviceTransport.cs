// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// One connection to a <see cref="InMemoryDevice"/>: the character channel that a session writes commands to and reads the answers from, on the manual clock of the test.
/// </summary>
/// <remarks>
/// <para>
/// A write is answered at once by the device, and the answer is readable from then on. <see cref="WaitForDataAsync"/> never sleeps: when nothing is readable it advances the manual clock by the whole timeout, so a wait that nothing ends (a device that
/// went silent, a wait loop that cannot end) costs no real time, and it trips a fuse after six hours of the clock, counted from the creation of the connection, instead of hanging the test.
/// </para>
/// <para>A connection is driven by one reader and writer, as the session drives its transport. The device closes it (<see cref="Close"/>) from any thread: data that is already readable stays readable, and a write after the close fails.</para>
/// </remarks>
/// <param name="device">The device that the connection talks to.</param>
/// <param name="time">The manual clock that the connection advances while it waits.</param>
internal sealed class InMemoryDeviceTransport(InMemoryDevice device, ManualTimeProvider time) : IDeviceTransport
{
	private static readonly TimeSpan _fuse = TimeSpan.FromHours(6);

	private readonly TimeSpan _fuseDeadline = time.Elapsed + _fuse;

	private readonly StringBuilder _readable = new();

	private volatile bool _closed;

	private bool _disposed;

	/// <summary>Gets the manual clock of the connection.</summary>
	internal ManualTimeProvider Time => time;

	/// <summary>Gets or sets whether the connection is in configuration mode; the device reads and changes it while it holds its lock.</summary>
	internal bool InConfig { get; set; }

	/// <inheritdoc/>
	public bool IsAlive => !_closed && !_disposed;

	/// <summary>Makes text readable now.</summary>
	/// <param name="text">The text the device sends.</param>
	internal void Emit(string text) => _ = _readable.Append(text);

	/// <summary>Closes the channel from the device side: data that is already readable stays readable.</summary>
	internal void Close() => _closed = true;

	/// <inheritdoc/>
	/// <exception cref="IOException">The device closed the channel.</exception>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_closed)
		{
			throw new IOException("The fake device closed the channel.");
		}

		Emit(device.Respond(this, data));
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		string text = _readable.ToString();
		_ = _readable.Clear();
		return text;
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The clock ran six hours past the creation of the connection.</exception>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_readable.Length > 0)
		{
			return ValueTask.FromResult(true);
		}

		if (!IsAlive)
		{
			return ValueTask.FromResult(false);
		}

		time.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
		if (time.Elapsed > _fuseDeadline)
		{
			throw new InvalidOperationException("Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.");
		}

		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_disposed = true;
		return ValueTask.CompletedTask;
	}
}
