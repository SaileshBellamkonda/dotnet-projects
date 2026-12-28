// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authority;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>A stream of the authority as a connection to relay, reached by its identifier only.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAuthorityStreamConnection(
	ISshServerStreamAuthority authority,
	SshAuthorityStreamId id,
	SshForwardingEndpoint? originator) : ISshForwardedConnection
{
	private Forwarding? _stream;
	private int _closed;

	public SshForwardingEndpoint? Originator => originator;

	public Stream Stream => LazyInitializer.EnsureInitialized(ref _stream, () => new Forwarding(authority, id));

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) =>
		authority.CompleteWritesAsync(id, cancellationToken);

	// Once: an identifier that was closed is refused.
	public ValueTask DisposeAsync() => Interlocked.Exchange(ref _closed, 1) == 0 ? authority.CloseAsync(id) : ValueTask.CompletedTask;

	private sealed class Forwarding(ISshServerStreamAuthority authority, SshAuthorityStreamId id) : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			authority.ReadAsync(id, buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			authority.WriteAsync(id, buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override void Flush() => FlushAsync(CancellationToken.None).GetAwaiter().GetResult();

		public override Task FlushAsync(CancellationToken cancellationToken) => authority.FlushAsync(id, cancellationToken).AsTask();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
