// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.FileSystem;

/// <summary>
/// An open folder.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.7.
/// </para>
/// </remarks>
public interface ISshSftpDirectory : IAsyncDisposable
{
	/// <summary>Lists the folder once.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The entries. They are read as the client asks for them.</returns>
	IAsyncEnumerable<SshSftpEntry> ReadEntriesAsync(CancellationToken cancellationToken = default);
}
