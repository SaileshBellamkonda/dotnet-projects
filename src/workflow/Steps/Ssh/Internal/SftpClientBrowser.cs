// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>Reads through a connected <see cref="SftpClient"/>, which it owns.</summary>
/// <param name="client">The connected client.</param>
internal sealed class SftpClientBrowser(SftpClient client) : ISftpBrowser
{
	/// <inheritdoc/>
	/// <remarks>
	/// SSH.NET asks the server for the canonical path first, which is what follows the links. An answer that is still a link is one the
	/// server could not resolve, as when it leads below nothing or to itself, so it counts as nothing.
	/// </remarks>
	public async Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			SftpFileAttributes found = await client.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false);
			return found.IsSymbolicLink
				? null
				: new SftpRemoteEntry(path, path, found.IsDirectory, IsLink: false, found.Size, found.LastWriteTimeUtc);
		}
		catch (SftpPathNotFoundException)
		{
			return null;
		}
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await foreach (ISftpFile file in client.ListDirectoryAsync(path, cancellationToken).ConfigureAwait(false))
		{
			yield return new SftpRemoteEntry(file.Name, file.FullName, file.IsDirectory, file.IsSymbolicLink, file.Length, file.LastWriteTimeUtc);
		}
	}

	/// <inheritdoc/>
	public void Dispose() => client.Dispose();
}
