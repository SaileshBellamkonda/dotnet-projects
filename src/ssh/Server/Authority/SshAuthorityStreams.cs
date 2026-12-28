// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The streams of one connection by the identifiers issued for them.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="violated">What is done when the protocol side asks for what it cannot have.</param>
internal sealed class SshAuthorityStreams(Action violated) : ISshServerStreamAuthority
{
	// Far above what a channel packet carries, so only a protocol side that misbehaves passes it.
	public const int LARGEST_DATA = 256 * 1024;

	private readonly Lock _gate = new();
	private readonly Dictionary<uint, (ISshForwardedConnection Stream, Action? Closed)> _open = [];
	private uint _issued;
	private bool _refused;
	private bool _stopped;

	/// <summary>Takes a stream and names it.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="closed">What to tell once the stream is closed.</param>
	/// <exception cref="InvalidOperationException">Thrown when no stream is taken any more; the caller keeps it.</exception>
	public SshAuthorityStreamId Issue(ISshForwardedConnection stream, Action? closed = null)
	{
		lock (_gate)
		{
			if (_stopped || _refused)
			{
				throw new InvalidOperationException("The connection is closing.");
			}

			// Never reused, so a closed identifier stays refused.
			_issued = checked(_issued + 1);
			_open.Add(_issued, (stream, closed));

			return new SshAuthorityStreamId(_issued);
		}
	}

	/// <summary>Takes no stream from now on; those that are open stay.</summary>
	public void StopIssuing()
	{
		lock (_gate)
		{
			_stopped = true;
		}
	}

	/// <summary>Takes no stream from now on and closes those that are open, without waiting for that.</summary>
	public void Shut()
	{
		uint[] open;

		lock (_gate)
		{
			_stopped = true;
			open = [.. _open.Keys];
		}

		foreach (uint stream in open)
		{
			_ = ReleaseAsync(new SshAuthorityStreamId(stream)).AsTask();
		}
	}

	/// <summary>Closes a stream the authority itself is done with, when it is still open.</summary>
	public ValueTask ReleaseAsync(SshAuthorityStreamId stream) =>
		TryRemove(stream, out ISshForwardedConnection? released) ? released.DisposeAsync() : ValueTask.CompletedTask;

	public ValueTask<int> ReadAsync(SshAuthorityStreamId stream, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		Find(stream).Stream.ReadAsync(buffer.Length > LARGEST_DATA ? buffer[..LARGEST_DATA] : buffer, cancellationToken);

	public ValueTask WriteAsync(SshAuthorityStreamId stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		data.Length > LARGEST_DATA
			? throw Refused()
			: Find(stream).Stream.WriteAsync(data, cancellationToken);

	public ValueTask FlushAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) =>
		new(Find(stream).Stream.FlushAsync(cancellationToken));

	public ValueTask CompleteWritesAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) =>
		Find(stream).CompleteWritesAsync(cancellationToken);

	// Closing an issued stream stays possible after a refusal, so that nothing it holds is left open.
	public ValueTask CloseAsync(SshAuthorityStreamId stream) =>
		TryRemove(stream, out ISshForwardedConnection? closed) ? closed.DisposeAsync() : throw Refused();

	private bool TryRemove(SshAuthorityStreamId stream, [NotNullWhen(true)] out ISshForwardedConnection? removed)
	{
		(ISshForwardedConnection Stream, Action? Closed) entry;

		lock (_gate)
		{
			if (!_open.Remove(stream.Value, out entry))
			{
				removed = null;

				return false;
			}
		}

		entry.Closed?.Invoke();
		removed = entry.Stream;

		return true;
	}

	private ISshForwardedConnection Find(SshAuthorityStreamId stream)
	{
		lock (_gate)
		{
			if (!_refused && _open.TryGetValue(stream.Value, out (ISshForwardedConnection Stream, Action? Closed) found))
			{
				return found.Stream;
			}
		}

		throw Refused();
	}

	// Nothing more passes once the protocol side has asked for what it cannot have.
	private SshDisconnectedException Refused()
	{
		lock (_gate)
		{
			_refused = true;
		}

		violated();

		return new SshDisconnectedException("The stream is not one of the connection.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}
}
