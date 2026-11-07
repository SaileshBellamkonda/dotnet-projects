// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// A source in memory that hands out at most a few bytes per read and counts the bytes it handed out, so that a test can tell how far a reader read. It can also wait, at its end, for a read to be canceled, so that a test can cancel a read that is under way, and it keeps the token of
/// the last read.
/// </summary>
/// <param name="content">The bytes of the source.</param>
/// <param name="chunk">The most bytes one read returns.</param>
/// <param name="ignoreToken">Whether a read ignores the token it is given, as a stream that does not support cancellation does.</param>
/// <param name="hangAtTheEnd">Whether the read at the end of the content waits until its token is canceled or <see cref="Release"/> is called, instead of returning no bytes.</param>
internal sealed class ChunkedStream(byte[] content, int chunk, bool ignoreToken = false, bool hangAtTheEnd = false) : MemoryStream(content)
{
	private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _hang = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private long _bytesRead;

	/// <summary>Gets the number of bytes that reads returned.</summary>
	/// <value>The count.</value>
	internal long BytesRead => Interlocked.Read(ref _bytesRead);

	/// <summary>Gets the token that the last read was given.</summary>
	/// <value>The token; <c>default</c> before the first read.</value>
	internal CancellationToken LastReadToken { get; private set; }

	/// <summary>Gets a task that completes when a read is waiting at the end of the content.</summary>
	/// <value>The task; it never completes for a source that does not hang at its end.</value>
	internal Task ReadWaiting => _waiting.Task;

	/// <summary>Ends the wait of a read that is waiting at the end of the content, as a canceled read.</summary>
	internal void Release() => _ = _hang.TrySetCanceled();

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		LastReadToken = cancellationToken;
		int read = await base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], ignoreToken ? CancellationToken.None : cancellationToken);
		_ = Interlocked.Add(ref _bytesRead, read);
		if (read == 0 && hangAtTheEnd)
		{
			_ = _waiting.TrySetResult();
			using CancellationTokenRegistration registration = cancellationToken.Register(static state => _ = ((TaskCompletionSource)state!).TrySetCanceled(), _hang);
			await _hang.Task;
		}

		return read;
	}
}
