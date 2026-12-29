// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// A scripted peer as one duplex stream: it hands out the bytes a test wrote for it, records what the client writes and says whether it was disposed.
/// </summary>
internal sealed class NetConfHelloScript : Stream
{
	private readonly Lock _gate = new();

	private readonly List<byte> _incoming = [];

	private readonly MemoryStream _written = new();

	private int _position;

	/// <summary>Gets or sets a value indicating whether the stream ends after the bytes; otherwise the peer stays silent.</summary>
	public bool Closes { get; init; }

	/// <summary>Gets or sets a value indicating whether the peer never takes what the client writes.</summary>
	public bool NeverReads { get; init; }

	/// <summary>Gets or sets the byte that the peer repeats without end after its bytes.</summary>
	public byte? Repeats { get; init; }

	/// <summary>Gets or sets how long the peer takes for each byte, on the clock of the test; zero for all at once.</summary>
	public TimeSpan Tick { get; init; }

	/// <summary>Gets or sets the clock of <see cref="Tick"/>.</summary>
	public TimeProvider Clock { get; init; } = TimeProvider.System;

	public bool IsDisposed { get; private set; }

	public byte[] Written
	{
		get
		{
			lock (_gate)
			{
				return _written.ToArray();
			}
		}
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

	/// <summary>Adds bytes that the peer sends.</summary>
	public NetConfHelloScript Sends(string text)
	{
		lock (_gate)
		{
			_incoming.AddRange(Encoding.UTF8.GetBytes(text));
		}

		return this;
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		if (Tick > TimeSpan.Zero)
		{
			await Task.Delay(Tick, Clock, cancellationToken);
		}

		lock (_gate)
		{
			int left = _incoming.Count - _position;
			if (left > 0)
			{
				int count = Math.Min(Tick > TimeSpan.Zero ? 1 : buffer.Length, left);
				CollectionsMarshal.AsSpan(_incoming).Slice(_position, count).CopyTo(buffer.Span);
				_position += count;
				return count;
			}
		}

		if (Repeats is { } repeated)
		{
			buffer.Span.Fill(repeated);
			return buffer.Length;
		}

		if (!Closes)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
		}

		return 0;
	}

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		if (NeverReads)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
		}

		lock (_gate)
		{
			_written.Write(buffer.Span);
		}
	}

	public override void Flush()
	{
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		IsDisposed = true;
		base.Dispose(disposing);
	}

	/// <summary>A server <c>hello</c> in end-of-message framing (RFC 6242 section 4.1).</summary>
	public static string Hello(string sessionId = "<session-id>4</session-id>", params string[] capabilities) =>
		"<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities>"
		+ string.Concat((capabilities.Length == 0 ? ["urn:ietf:params:netconf:base:1.0", "urn:ietf:params:netconf:base:1.1"] : capabilities).Select(static uri => $"<capability>{uri}</capability>"))
		+ $"</capabilities>{sessionId}</hello>]]>]]>";
}
