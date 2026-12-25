// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// Agent connections that do what a well-behaved agent would not: answer with any bytes and then end, or stay silent and
/// ignore cancellation.
/// </summary>
internal sealed class RawAgent(Func<int, RawDuplex> connect) : ISshAgentConnector
{
	private int _connections;

	public int Connections => _connections;

	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshDuplex>(connect(Interlocked.Increment(ref _connections) - 1));
}

/// <summary>A connection that reads from a script. What is written to it is dropped.</summary>
internal sealed class RawDuplex(byte[] reply, bool silent = false) : Stream, ISshDuplex
{
	/// <summary>Gets or sets what disposing the connection throws, after it has been disposed.</summary>
	public Exception? DisposeFailure { get; set; }

	private readonly TaskCompletionSource<int> _silence = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private int _position;

	/// <summary>Gets a task that completes when the connection has been disposed.</summary>
	public Task Disposed => _disposed.Task;

	public Stream Stream => this;

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int count = Math.Min(buffer.Length, reply.Length - _position);

		// A silent connection never ends a read, whatever the token says.
		if (count == 0 && silent)
		{
			return new ValueTask<int>(_silence.Task);
		}

		reply.AsMemory(_position, count).CopyTo(buffer);
		_position += count;

		return ValueTask.FromResult(count);
	}

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public override void Flush()
	{
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		_silence.TrySetException(new ObjectDisposedException(nameof(RawDuplex)));
		_disposed.TrySetResult();
		base.Dispose(disposing);
	}

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync();

		if (DisposeFailure is { } failure)
		{
			DisposeFailure = null;

			throw failure;
		}
	}
}
