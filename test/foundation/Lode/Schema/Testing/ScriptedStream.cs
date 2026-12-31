// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// The connection of a server that gives one prepared answer once it is written to.
/// </summary>
/// <param name="response">The bytes of the response, as ASCII text.</param>
internal sealed class ScriptedStream(string response) : Stream
{
	private readonly MemoryStream _response = new(Encoding.ASCII.GetBytes(response));
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => true;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		await _asked.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		return _response.Read(buffer.Span);
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count)
		=> _asked.TrySetResult();

	/// <inheritdoc/>
	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		_asked.TrySetResult();
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_asked.TrySetResult();
			_response.Dispose();
		}

		base.Dispose(disposing);
	}
}
