// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The streams of one connection by the identifiers issued for them.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="violated">What is done when the protocol side asks for what it cannot have.</param>
internal sealed class SshAuthorityStreams(Action violated) : ISshServerStreamAuthority
{
	// Far above what a channel packet carries, so only a protocol side that misbehaves passes it.
	public const int LARGEST_DATA = 256 * 1024;

	private readonly Lock _gate = new();
	private readonly Dictionary<uint, ISshForwardedConnection> _open = [];
	private uint _issued;
	private bool _refused;

	/// <summary>Takes a stream and names it.</summary>
	public SshAuthorityStreamId Issue(ISshForwardedConnection stream)
	{
		lock (_gate)
		{
			// Never reused, so a closed identifier stays refused.
			_issued = checked(_issued + 1);
			_open.Add(_issued, stream);

			return new SshAuthorityStreamId(_issued);
		}
	}

	/// <summary>Closes a stream the authority itself is done with, when it is still open.</summary>
	public ValueTask ReleaseAsync(SshAuthorityStreamId stream)
	{
		ISshForwardedConnection? released;

		lock (_gate)
		{
			_ = _open.Remove(stream.Value, out released);
		}

		return released?.DisposeAsync() ?? ValueTask.CompletedTask;
	}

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

	public ValueTask CloseAsync(SshAuthorityStreamId stream)
	{
		ISshForwardedConnection? closed;

		// Closing an issued stream stays possible after a refusal, so that nothing it holds is left open.
		lock (_gate)
		{
			_ = _open.Remove(stream.Value, out closed);
		}

		return closed?.DisposeAsync() ?? throw Refused();
	}

	private ISshForwardedConnection Find(SshAuthorityStreamId stream)
	{
		lock (_gate)
		{
			if (!_refused && _open.TryGetValue(stream.Value, out ISshForwardedConnection? found))
			{
				return found;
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
