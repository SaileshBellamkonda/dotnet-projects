// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// UTF-8 whose decoder holds the reader thread of a shell transport inside its first decode until the test lets it go, so that a test decides what the connection does while the reader is
/// behind the stream: what the device sends in the meantime reaches the library, and the reader delivers it afterwards.
/// </summary>
/// <remarks>Only the reader thread of the transport is held, and only once: any other thread that decodes with this encoding, and every later decode, runs straight through.</remarks>
internal sealed class StallingEncoding : UTF8Encoding
{
	private const string READER_THREAD_NAME = "nt-ssh-reader";

	private static readonly TimeSpan _stallLimit = TimeSpan.FromSeconds(30);

	private readonly TaskCompletionSource _stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _armed = 1;

	/// <summary>Initializes a new instance of the <see cref="StallingEncoding"/> class.</summary>
	internal StallingEncoding()
		: base(encoderShouldEmitUTF8Identifier: false)
	{
	}

	/// <summary>Waits until the reader thread is held inside its first decode.</summary>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the reader is held; <see langword="false"/> when the time elapsed first.</returns>
	internal bool WaitUntilStalled(TimeSpan timeout, CancellationToken cancellationToken) => _stalled.Task.Wait(timeout, cancellationToken);

	/// <summary>Lets the held reader go on.</summary>
	/// <remarks>Idempotent. A reader that is never released goes on by itself after 30 seconds, so a test that fails cannot leave a thread blocked for ever.</remarks>
	internal void Release() => _ = _released.TrySetResult();

	/// <inheritdoc/>
	public override Decoder GetDecoder() => new StallingDecoder(this, base.GetDecoder());

	private void StallTheReader()
	{
		if (!string.Equals(Thread.CurrentThread.Name, READER_THREAD_NAME, StringComparison.Ordinal) || Interlocked.Exchange(ref _armed, 0) == 0)
		{
			return;
		}

		_ = _stalled.TrySetResult();
		_ = _released.Task.Wait(_stallLimit);
	}

	/// <summary>A decoder that is the decoder of UTF-8 and holds the reader thread of the transport once, when it decodes for the first time.</summary>
	private sealed class StallingDecoder(StallingEncoding owner, Decoder inner) : Decoder
	{
		/// <inheritdoc/>
		public override int GetCharCount(byte[] bytes, int index, int count) => inner.GetCharCount(bytes, index, count);

		/// <inheritdoc/>
		public override int GetCharCount(byte[] bytes, int index, int count, bool flush) => inner.GetCharCount(bytes, index, count, flush);

		/// <inheritdoc/>
		public override int GetCharCount(ReadOnlySpan<byte> bytes, bool flush) => inner.GetCharCount(bytes, flush);

		/// <inheritdoc/>
		public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) => inner.GetChars(bytes, byteIndex, byteCount, chars, charIndex);

		/// <inheritdoc/>
		public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex, bool flush) =>
			inner.GetChars(bytes, byteIndex, byteCount, chars, charIndex, flush);

		/// <inheritdoc/>
		public override int GetChars(ReadOnlySpan<byte> bytes, Span<char> chars, bool flush)
		{
			owner.StallTheReader();
			return inner.GetChars(bytes, chars, flush);
		}

		/// <inheritdoc/>
		public override void Reset() => inner.Reset();
	}
}
