// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// The recording of one session channel. Data is recorded before it goes on, and a session whose data cannot be recorded
/// ends.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshServerRecording : IAsyncDisposable
{
	private readonly ISshSessionRecording _recording;
	private readonly ISshChannel _channel;
	private readonly ILogger _logger;
	private Func<bool>? _echoes;
	private int _ended;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The recorded channel owns nothing of its own.")]
	public SshServerRecording(ISshSessionRecording recording, ISshChannel channel, ILogger logger)
	{
		_recording = recording;
		_channel = channel;
		_logger = logger;
		Channel = new RecordedChannel(channel, this);
	}

	/// <summary>Gets the channel a program uses, whose data is recorded on its way.</summary>
	public ISshChannel Channel { get; }

	public void ReportEcho(Func<bool> echoes) => Volatile.Write(ref _echoes, echoes);

	public async ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken)
	{
		// A size that comes once the recording is complete is not part of it.
		if (Ended)
		{
			return;
		}

		try
		{
			await _recording.WriteResizeAsync(size.Columns, size.Rows, cancellationToken).ConfigureAwait(false);
		}
		catch (ObjectDisposedException) when (Ended)
		{
			// The recording was completed meanwhile.
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			await EndSessionAsync(exception).ConfigureAwait(false);
		}
	}

	/// <summary>Records how the program ended and completes the recording.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recording is a plug-in; the session is over either way.")]
	public async ValueTask CompleteAsync(SshSessionExit exit)
	{
		try
		{
			if (exit.SignalName is { } signal)
			{
				await _recording.WriteExitSignalAsync(signal).ConfigureAwait(false);
			}
			else if (exit.ExitStatus is { } status)
			{
				await _recording.WriteExitStatusAsync(status).ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			Failed(exception);
		}

		await DisposeAsync().ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recording is a plug-in; the session is over either way.")]
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _ended, 1) != 0)
		{
			return;
		}

		try
		{
			await _recording.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			Failed(exception);
		}
	}

	private bool Ended => Volatile.Read(ref _ended) != 0;

	// What the complete recording cannot take is not sent either. The channel stays, so the client still learns how the
	// program ended.
	private async ValueTask OutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		if (Ended)
		{
			throw Complete();
		}

		try
		{
			await _recording.WriteOutputAsync(data, cancellationToken).ConfigureAwait(false);
		}
		catch (ObjectDisposedException) when (Ended)
		{
			throw Complete();
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			await EndSessionAsync(exception).ConfigureAwait(false);

			throw Unrecorded(exception);
		}
	}

	// The data has left the channel, so it is recorded whatever becomes of the read.
	private async ValueTask InputAsync(ReadOnlyMemory<byte> data)
	{
		if (Ended || !_recording.RecordsInput)
		{
			return;
		}

		// Echo is off for a password; it is asked now, when the program gets the data.
		if (Volatile.Read(ref _echoes) is { } echoes && !echoes() && !_recording.RecordsUnechoedInput)
		{
			return;
		}

		try
		{
			await _recording.WriteInputAsync(data).ConfigureAwait(false);
		}
		catch (ObjectDisposedException) when (Ended)
		{
			// The program is over, so what it still reads goes unrecorded.
		}
		catch (Exception exception)
		{
			await EndSessionAsync(exception).ConfigureAwait(false);

			throw Unrecorded(exception);
		}
	}

	private async ValueTask EndSessionAsync(Exception exception)
	{
		Failed(exception);
		await _channel.DisposeAsync().ConfigureAwait(false);
	}

	private void Failed(Exception exception) =>
		SshServerLog.PluginFailed(_logger, "session recording", SshServerTelemetry.ErrorType(exception));

	private static IOException Unrecorded(Exception exception) => new("The session cannot be recorded, so it ends.", exception);

	private static IOException Complete() => new("The recording of the session is complete, so nothing more is sent.");

	private sealed class RecordedChannel(ISshChannel inner, SshServerRecording recording) : ISshChannel
	{
		private readonly ConcurrentDictionary<uint, Stream> _extended = new();
		private RecordedStream? _stream;

		public ISshConnection Connection => inner.Connection;

		public string ChannelType => inner.ChannelType;

		public ReadOnlyMemory<byte> PeerData => inner.PeerData;

		public Task Closed => inner.Closed;

		public Stream Stream => LazyInitializer.EnsureInitialized(ref _stream, () => new RecordedStream(inner.Stream, recording));

		public Stream GetExtendedDataStream(uint dataType) => _extended.GetOrAdd(
			dataType,
			static (type, given) => new RecordedStream(given.inner.GetExtendedDataStream(type), given.recording),
			(inner, recording));

		public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
			inner.SendRequestAsync(request, cancellationToken);

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	// What is written is output and what is read is input.
	private sealed class RecordedStream(Stream inner, SshServerRecording recording) : Stream
	{
		public override bool CanRead => inner.CanRead;

		public override bool CanSeek => false;

		public override bool CanWrite => inner.CanWrite;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

			if (read > 0)
			{
				await recording.InputAsync(buffer[..read]).ConfigureAwait(false);
			}

			return read;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			await recording.OutputAsync(buffer, cancellationToken).ConfigureAwait(false);
			await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override void Flush() => inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				inner.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
