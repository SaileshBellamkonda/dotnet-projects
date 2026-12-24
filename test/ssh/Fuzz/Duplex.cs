// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Fuzz;

/// <summary>A peer that says what it was given and then ends, and takes whatever it is told.</summary>
internal sealed class Duplex(byte[] said) : Stream, ISshDuplex, ISshCarrier
{
	private readonly MemoryStream _said = new(said);

	public Stream Stream => this;

	public EndPoint? RemoteEndPoint => null;

	public EndPoint? LocalEndPoint => null;

	public override bool CanRead => true;

	public override bool CanWrite => true;

	public override bool CanSeek => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override int Read(byte[] buffer, int offset, int count) => _said.Read(buffer, offset, count);

	public override int Read(Span<byte> buffer) => _said.Read(buffer);

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(_said.Read(buffer.Span));

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		Task.FromResult(_said.Read(buffer, offset, count));

	public override void Write(byte[] buffer, int offset, int count)
	{
	}

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Task.CompletedTask;

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();
}
