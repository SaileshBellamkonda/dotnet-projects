// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 section 6.7. The entries "." and ".." are not listed.
internal sealed class SshSftpLocalFolder(ISshSftpDisk disk, string[] path, SafeFileHandle folder) : ISshSftpDirectory
{
	public async IAsyncEnumerable<SshSftpEntry> ReadEntriesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		await ValueTask.CompletedTask.ConfigureAwait(false);

		foreach (SshSftpEntry entry in disk.List(folder, path))
		{
			cancellationToken.ThrowIfCancellationRequested();

			yield return entry;
		}
	}

	public ValueTask DisposeAsync()
	{
		folder.Dispose();

		return ValueTask.CompletedTask;
	}
}
