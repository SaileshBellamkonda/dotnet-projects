// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.FileSystem;

/// <summary>
/// An open file.
/// </summary>
/// <remarks>
/// <para>
/// Reads and writes name their offset, as the requests do, so there is no position to keep. A server calls the members
/// of one file one at a time, in the order the client asked. A file a client opened takes several reads and writes at
/// once, which take effect in the order they were called. A member that fails throws <see cref="SshSftpException"/>.
/// Disposing a file a client wrote to is such a member: it throws when the server refuses the close or does not confirm
/// it, since what was written may then be lost.
/// </para>
/// <para>
/// A file a client opened with <see cref="Models.SshSftpOpenOptions.Text"/>, from version 4, is read and written in
/// sequence: the offsets are not used, and line ends are converted between those of the server and those of this system.
/// A part of a line end at the end of what is written is sent with the next write or when the file is closed.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.1 and 6.4; draft-ietf-secsh-filexfer-13 sections 8.2 and 8.8.
/// </para>
/// </remarks>
public interface ISshSftpFile : IAsyncDisposable
{
	/// <summary>Reads from the file.</summary>
	/// <param name="offset">Where to read from, in bytes.</param>
	/// <param name="buffer">Receives the data. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the number of bytes read, which fills the buffer unless the file
	/// ends first; 0 at or after its end.
	/// </returns>
	ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default);

	/// <summary>Writes to the file. A gap before the offset reads as zeros.</summary>
	/// <param name="offset">Where to write, in bytes; not used for a file opened to append.</param>
	/// <param name="data">The data, all of which is written. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the data is written.</returns>
	ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

	/// <summary>Gets the attributes of the open file.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the attributes.</returns>
	ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default);

	/// <summary>Sets attributes of the open file.</summary>
	/// <param name="attributes">The attributes to set.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when they are set.</returns>
	ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default);

	/// <summary>Locks a range of bytes.</summary>
	/// <param name="offset">The start of the range.</param>
	/// <param name="length">The length of the range.</param>
	/// <param name="modes">What others are kept from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the lock is held.</returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.OperationUnsupported"/> by a backend without locks.
	/// </exception>
	ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default);

	/// <summary>Releases a lock of the same range.</summary>
	/// <param name="offset">The start of the range.</param>
	/// <param name="length">The length of the range.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the lock is released.</returns>
	ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default);
}
