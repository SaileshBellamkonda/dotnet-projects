// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// What TLS reads from and writes to: a carrier that need not take a synchronous write.
/// </summary>
/// <remarks>
/// <para>
/// On Windows the platform writes the alert of a refused certificate synchronously, before it reports why it refused it.
/// What the carrier throws there would replace that reason, so such a write is held and sent when
/// <see cref="SendHeldAsync"/> is called. The stream under it is never closed.
/// </para>
/// <para>
/// The sources of the syslog transport link this file.
/// </para>
/// <para>
/// Specification: RFC 8446 section 6.2. Carrying SSH inside TLS is GoldBull design.
/// </para>
/// </remarks>
internal sealed class SshTlsAlertStream(Stream inner) : Stream
{
	private byte[]? _held;

	public override bool CanRead => inner.CanRead;

	public override bool CanSeek => false;

	public override bool CanWrite => inner.CanWrite;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <summary>Sends what was written synchronously, if anything.</summary>
	public async Task SendHeldAsync(CancellationToken cancellationToken)
	{
		if (Interlocked.Exchange(ref _held, null) is { } held)
		{
			await inner.WriteAsync(held, cancellationToken).ConfigureAwait(false);
			await inner.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		inner.ReadAsync(buffer, cancellationToken);

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		_held is null ? inner.WriteAsync(buffer, cancellationToken) : WriteAfterHeldAsync(buffer, cancellationToken);

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

	public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

	public override void Write(ReadOnlySpan<byte> buffer) => _held = [.. _held ?? [], .. buffer];

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	private async ValueTask WriteAfterHeldAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
	{
		await SendHeldAsync(cancellationToken).ConfigureAwait(false);
		await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
	}
}
