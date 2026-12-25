// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;

namespace GoldBull.Ssh.Automation.Doubles;

/// <summary>A shell channel whose output the test writes and whose input the test reads.</summary>
internal sealed class FakeShell : ISshChannel
{
	// No back pressure: a test writes without end while the automation may have stopped reading.
	private readonly Pipe _output = new(new PipeOptions(pauseWriterThreshold: 0));
	private readonly Pipe _errors = new(new PipeOptions(pauseWriterThreshold: 0));
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Duplex _stream;
	private readonly Stream _errorStream;
	private readonly MemoryStream _sent = new();
	private readonly Lock _gate = new();

	public FakeShell()
	{
		_stream = new Duplex(_output.Reader.AsStream(), _sent, _gate);
		_errorStream = _errors.Reader.AsStream();
	}

	/// <summary>Gets everything the automation sent, as text.</summary>
	public string Sent
	{
		get
		{
			lock (_gate)
			{
				return Encoding.UTF8.GetString(_sent.ToArray());
			}
		}
	}

	public ISshConnection Connection => throw new NotSupportedException();

	public string ChannelType => "session";

	public ReadOnlyMemory<byte> PeerData => ReadOnlyMemory<byte>.Empty;

	public Task Closed => _closed.Task;

	public Stream Stream => _stream;

	public Stream GetExtendedDataStream(uint dataType) => dataType == SshExtendedDataTypes.STANDARD_ERROR ? _errorStream : throw new NotSupportedException();

	public async Task WriteAsync(ReadOnlyMemory<byte> bytes) => await _output.Writer.WriteAsync(bytes);

	public Task WriteAsync(string text) => WriteAsync(Encoding.UTF8.GetBytes(text));

	public async Task WriteErrorAsync(string text) => await _errors.Writer.WriteAsync(Encoding.UTF8.GetBytes(text));

	/// <summary>Closes the channel, as the server does.</summary>
	public async Task CloseAsync()
	{
		await _output.Writer.CompleteAsync();
		await _errors.Writer.CompleteAsync();
		_closed.TrySetResult();
	}

	public async Task UntilSentAsync(string text, CancellationToken cancellationToken)
	{
		while (!Sent.Contains(text, StringComparison.Ordinal))
		{
			await Task.Delay(10, cancellationToken);
		}
	}

	public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		await CloseAsync();
		await _stream.DisposeAsync();
		await _errorStream.DisposeAsync();
		await _sent.DisposeAsync();
	}

	private sealed class Duplex(Stream input, MemoryStream output, Lock gate) : Stream
	{
		private readonly Stream _input = input;
		private readonly MemoryStream _output = output;
		private readonly Lock _gate = gate;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => _input.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _input.ReadAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			_input.ReadAsync(buffer, offset, count, cancellationToken);

		public override void Write(byte[] buffer, int offset, int count)
		{
			lock (_gate)
			{
				_output.Write(buffer, offset, count);
			}
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_input.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
