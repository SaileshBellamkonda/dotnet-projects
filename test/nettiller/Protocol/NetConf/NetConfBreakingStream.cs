// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A stream that fails when it is asked to send a message that holds a given text, as a connection that breaks while the message is on its way.</summary>
/// <param name="inner">The stream that is wrapped.</param>
/// <param name="text">The text that breaks the connection.</param>
internal sealed class NetConfBreakingStream(Stream inner, string text) : Stream
{
	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		Encoding.UTF8.GetString(buffer.Span).Contains(text, StringComparison.Ordinal) ? throw new IOException("broken-fake") : inner.WriteAsync(buffer, cancellationToken);

	public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

	public override void Flush() => inner.Flush();

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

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
