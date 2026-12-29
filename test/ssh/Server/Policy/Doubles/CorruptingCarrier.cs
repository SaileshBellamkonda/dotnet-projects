// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>
/// A carrier that, once armed, flips bits of the first byte of the next write. Under counter mode the same bits of the
/// plaintext flip, so the length of a packet can be made huge without knowing the keys.
/// </summary>
internal sealed class CorruptingCarrier(ISshCarrier inner) : ISshCarrier
{
	private CorruptingStream? _stream;

	public Stream Stream => _stream ??= new CorruptingStream(inner.Stream);

	public EndPoint? RemoteEndPoint => inner.RemoteEndPoint;

	public EndPoint? LocalEndPoint => inner.LocalEndPoint;

	/// <summary>Flips the bits of <paramref name="mask"/> in the first byte of the next write.</summary>
	public void Arm(byte mask) => ((CorruptingStream)Stream).Mask = mask;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => inner.DisposeAsync();

	private sealed class CorruptingStream(Stream inner) : Stream
	{
		public byte Mask { get; set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.ReadAsync(buffer, cancellationToken);

		public override void Write(byte[] buffer, int offset, int count) => inner.Write(Corrupt(buffer.AsSpan(offset, count)));

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.WriteAsync(Corrupt(buffer.Span), cancellationToken);

		public override void Flush() => inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		private byte[] Corrupt(ReadOnlySpan<byte> data)
		{
			byte[] copy = data.ToArray();

			if (copy.Length > 0)
			{
				copy[0] ^= Mask;
				Mask = 0;
			}

			return copy;
		}
	}
}
