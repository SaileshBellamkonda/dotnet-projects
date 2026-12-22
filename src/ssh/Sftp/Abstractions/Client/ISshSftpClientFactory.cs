// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// Opens file transfer on connections.
/// </summary>
/// <remarks>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 4; draft-ietf-secsh-filexfer-13 section 5.
/// </para>
/// </remarks>
public interface ISshSftpClientFactory
{
	/// <summary>Opens a channel, starts the subsystem and agrees on a version.</summary>
	/// <param name="connection">An authenticated connection, which stays the caller's.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the client, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when file transfer is not enabled; nothing has been sent then.
	/// </exception>
	/// <exception cref="SshSftpException">
	/// Thrown with <c>OperationUnsupported</c> when the server answers with a version outside the configured range.
	/// </exception>
	ValueTask<ISshSftpClient> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default);
}
