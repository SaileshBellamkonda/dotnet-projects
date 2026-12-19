// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.NetTiller.Core.Endpoints;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>One SSH channel seen as a neutral channel.</summary>
/// <remarks>
/// <para>
/// An SSH channel ends its streams when the connection is lost, as when the device ends them. The neutral contract reports a lost connection as a failure, so the streams here throw a
/// <see cref="DeviceConnectionException"/> where the SSH stream ends and the connection is gone.
/// </para>
/// <para>
/// The connection can still count as up for a moment while the SSH library takes it down, after the streams have ended. A command knows that it was cut off, and is asked without waiting for one that
/// still runs. A forward knows nothing of the kind, so its end waits a quarter of a second for the connection to report its loss.
/// </para>
/// </remarks>
internal sealed class SshDeviceChannel : IDeviceChannel
{
	private const string LOST_MESSAGE = "The connection to the device was lost or closed.";

	private static readonly TimeSpan _forwardLossWait = TimeSpan.FromMilliseconds(250);

	private static readonly TimeSpan _forwardLossPoll = TimeSpan.FromMilliseconds(5);

	private readonly ISshChannel _channel;

	private readonly Func<bool> _isConnected;

	private volatile bool _lost;

	/// <summary>Initializes a new instance of the <see cref="SshDeviceChannel"/> class.</summary>
	/// <param name="channel">The SSH channel, which this instance owns.</param>
	/// <param name="kind">The kind the channel was opened as.</param>
	/// <param name="isConnected">Tells whether the connection of the channel is still up.</param>
	internal SshDeviceChannel(ISshChannel channel, DeviceChannelKind kind, Func<bool> isConnected)
	{
		_channel = channel;
		_isConnected = isConnected;
		Kind = kind;
		Stream = new ConnectionBoundStream(channel.Stream, this);
		ErrorStream = channel.ErrorStream is { } error ? new ConnectionBoundStream(error, this) : null;
	}

	/// <inheritdoc/>
	public DeviceChannelKind Kind { get; }

	/// <inheritdoc/>
	public Stream Stream { get; }

	/// <inheritdoc/>
	public Stream? ErrorStream { get; }

	/// <inheritdoc/>
	public ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default) => _channel.CompleteWritingAsync(cancellationToken);

	/// <inheritdoc/>
	public async ValueTask<DeviceChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		SshChannelExit exit = await _channel.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
		return new DeviceChannelExit(exit.ExitStatus, exit.ExitSignal);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _channel.DisposeAsync();

	private void ThrowIfLost()
	{
		if (_lost || !_isConnected())
		{
			_lost = true;
			throw new DeviceConnectionException(LOST_MESSAGE);
		}
	}

	// Runs where a stream of the channel has ended, and throws when it ended because the connection did.
	private async ValueTask CheckEndAsync()
	{
		ThrowIfLost();
		if (Kind != DeviceChannelKind.Command)
		{
			long started = Stopwatch.GetTimestamp();
			while (Stopwatch.GetElapsedTime(started) < _forwardLossWait)
			{
				await Task.Delay(_forwardLossPoll).ConfigureAwait(false);
				ThrowIfLost();
			}

			return;
		}

		try
		{
			// A token that is cancelled already: a command that ended reports how, one that still runs is not waited for.
			_ = await _channel.WaitForExitAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The command still runs.
		}
		catch (ObjectDisposedException)
		{
			// The channel was disposed by its owner.
		}
		catch (DeviceConnectionException)
		{
			_lost = true;
			throw;
		}
	}

	// The stream of the SSH channel, with the end of the data turned into a failure once the connection is gone. Disposing it does nothing: the channel owns its streams.
	private sealed class ConnectionBoundStream(Stream inner, SshDeviceChannel owner) : Stream
	{
		public override bool CanRead => inner.CanRead;

		public override bool CanSeek => false;

		public override bool CanWrite => inner.CanWrite;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

			// A read into an empty buffer returns zero whatever the state of the channel.
			if (read == 0 && !buffer.IsEmpty)
			{
				await owner.CheckEndAsync().ConfigureAwait(false);
			}

			return read;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count) => Ended(inner.Read(buffer, offset, count), count);

		public override int Read(Span<byte> buffer) => Ended(inner.Read(buffer), buffer.Length);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			owner.ThrowIfLost();
			return inner.WriteAsync(buffer, cancellationToken);
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override void Write(byte[] buffer, int offset, int count)
		{
			owner.ThrowIfLost();
			inner.Write(buffer, offset, count);
		}

		public override void Write(ReadOnlySpan<byte> buffer)
		{
			owner.ThrowIfLost();
			inner.Write(buffer);
		}

		public override void Flush() => inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		private int Ended(int read, int wanted)
		{
			if (read == 0 && wanted > 0)
			{
				owner.CheckEndAsync().AsTask().GetAwaiter().GetResult();
			}

			return read;
		}
	}
}
