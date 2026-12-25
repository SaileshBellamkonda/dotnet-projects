// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A carrier that notes when bytes last arrived over the carrier under it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshActivityCarrier : ISshCarrier
{
	private readonly ISshCarrier _inner;
	private readonly TimeProvider _clock;
	private long _lastRead;
	private long _reads;

	public SshActivityCarrier(ISshCarrier inner, TimeProvider clock)
	{
		_inner = inner;
		_clock = clock;
		_lastRead = clock.GetTimestamp();
		Stream = new Counted(this, inner.Stream);
	}

	public Stream Stream { get; }

	public EndPoint? RemoteEndPoint => _inner.RemoteEndPoint;

	public EndPoint? LocalEndPoint => _inner.LocalEndPoint;

	/// <summary>Gets the timestamp of the clock at which bytes last arrived.</summary>
	public long LastRead => Interlocked.Read(ref _lastRead);

	/// <summary>Gets how many reads brought bytes.</summary>
	public long Reads => Interlocked.Read(ref _reads);

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => _inner.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => _inner.DisposeAsync();

	private void Note(int count)
	{
		if (count > 0)
		{
			Interlocked.Exchange(ref _lastRead, _clock.GetTimestamp());
			Interlocked.Increment(ref _reads);
		}
	}

	private sealed class Counted(SshActivityCarrier carrier, Stream inner) : Stream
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
			int count = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			carrier.Note(count);

			return count;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count)
		{
			int read = inner.Read(buffer, offset, count);
			carrier.Note(read);

			return read;
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.WriteAsync(buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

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
