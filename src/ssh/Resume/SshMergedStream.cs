// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The output and the errors of an ordinary session as one stream, as a resumable session has them. It reads each only as
/// fast as it is read itself.
/// </summary>
/// <remarks>Specification: RFC 4254 section 5.2.</remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The channel of the session owns the streams.")]
internal sealed class SshMergedStream : Stream
{
	private const int CHUNK = 32 * 1024;

	private readonly Stream _output;
	private readonly System.Threading.Channels.Channel<ReadOnlyMemory<byte>> _blocks =
		System.Threading.Channels.Channel.CreateBounded<ReadOnlyMemory<byte>>(1);

	private ReadOnlyMemory<byte> _block;

	public SshMergedStream(Stream output, Stream errors)
	{
		_output = output;
		_ = Task.WhenAll(PumpAsync(output), PumpAsync(errors)).ContinueWith(
			pumped => _blocks.Writer.TryComplete(pumped.Exception?.InnerException),
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);
	}

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (_block.IsEmpty)
		{
			if (!await _blocks.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				return 0;
			}

			_ = _blocks.Reader.TryRead(out _block);
		}

		int count = Math.Min(buffer.Length, _block.Length);
		_block[..count].CopyTo(buffer);
		_block = _block[count..];

		return count;
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override int Read(byte[] buffer, int offset, int count) =>
		ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		_output.WriteAsync(buffer, cancellationToken);

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		_output.WriteAsync(buffer, offset, count, cancellationToken);

	public override void Write(byte[] buffer, int offset, int count) => _output.Write(buffer, offset, count);

	public override void Flush() => _output.Flush();

	public override Task FlushAsync(CancellationToken cancellationToken) => _output.FlushAsync(cancellationToken);

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	private async Task PumpAsync(Stream source)
	{
		while (true)
		{
			byte[] block = new byte[CHUNK];
			int count = await source.ReadAsync(block).ConfigureAwait(false);

			if (count == 0)
			{
				return;
			}

			await _blocks.Writer.WriteAsync(block.AsMemory(0, count)).ConfigureAwait(false);
		}
	}
}
