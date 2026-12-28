// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The streams an authority owns, which the protocol side reaches by identifier only.</summary>
/// <remarks>
/// <para>
/// Each operation passes straight to the stream, so the authority holds no data: a write waits while the stream takes
/// none, and a read gives at most what the caller has room for, which is its credit. A write larger than a fixed limit,
/// and an identifier that was never issued or has been closed, are refused and end the connection.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal interface ISshServerStreamAuthority
{
	/// <summary>Reads what a stream has for the client.</summary>
	/// <param name="stream">A stream the authority issued.</param>
	/// <param name="buffer">Where the data goes; its length is the credit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns how much was read; zero at the end of the stream.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the identifier is refused.</exception>
	ValueTask<int> ReadAsync(SshAuthorityStreamId stream, Memory<byte> buffer, CancellationToken cancellationToken = default);

	/// <summary>Writes what the client sent to a stream.</summary>
	/// <param name="stream">A stream the authority issued.</param>
	/// <param name="data">The data.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the stream has taken the data.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the identifier or the size is refused.</exception>
	ValueTask WriteAsync(SshAuthorityStreamId stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

	/// <summary>Flushes what was written to a stream.</summary>
	/// <param name="stream">A stream the authority issued.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the stream has flushed.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the identifier is refused.</exception>
	ValueTask FlushAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default);

	/// <summary>Sends the end of file to a stream.</summary>
	/// <param name="stream">A stream the authority issued.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the stream knows.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the identifier is refused.</exception>
	ValueTask CompleteWritesAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default);

	/// <summary>Closes a stream; its identifier is not taken again.</summary>
	/// <param name="stream">A stream the authority issued.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the stream is closed.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the identifier is refused.</exception>
	ValueTask CloseAsync(SshAuthorityStreamId stream);
}
