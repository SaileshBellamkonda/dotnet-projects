// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Bytes in both directions, whose sending side can be ended on its own.
/// </summary>
/// <remarks>
/// <para>
/// Disposing it closes both directions. One reader and one writer can use it at the same time.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.3.
/// </para>
/// </remarks>
public interface ISshDuplex : IAsyncDisposable
{
	/// <summary>Gets the bytes as a stream.</summary>
	/// <value>
	/// Reading returns zero bytes after the other side's end of file. Writing waits until the other side can take the
	/// data. Disposing the stream is the same as disposing this object, and doing both closes once. A read or write never
	/// ends short without saying so: cancelled, it throws <see cref="OperationCanceledException"/>; on a lost connection,
	/// <see cref="Models.SshDisconnectedException"/>; pending or made after this side disposed it,
	/// <see cref="ObjectDisposedException"/>.
	/// </value>
	Stream Stream { get; }

	/// <summary>Sends end of file: no more data will be written. Reading goes on.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when written data and the end of file are accepted for sending.</returns>
	ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default);
}
