// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>Reads through a connected <see cref="SftpClient"/>, which it owns.</summary>
/// <param name="client">The connected client.</param>
internal sealed class SftpClientConnection(SftpClient client) : ISftpConnection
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
			ISftpFile found = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
			return found.IsSymbolicLink ? null : Entry(found);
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
			yield return Entry(file);
		}
	}

	/// <inheritdoc/>
	/// <remarks>The delete methods of the client resolve a link first, those of a listed entry send its name as it is.</remarks>
	public Task DeleteAsync(SftpRemoteEntry listed, CancellationToken cancellationToken)
		=> Library(listed).DeleteAsync(cancellationToken);

	/// <inheritdoc/>
	/// <remarks>The rename method of the client resolves both names first, that of a listed entry sends them as they are.</remarks>
	public Task RenameAsync(SftpRemoteEntry listed, string destination, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// SSH.NET has no asynchronous form; the operation timeout of the client bounds it
		Library(listed).MoveTo(destination);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
		=> client.CreateDirectoryAsync(path, cancellationToken);

	/// <inheritdoc/>
	public void Dispose() => client.Dispose();

	private static ISftpFile Library(SftpRemoteEntry listed)
		=> listed.Listed ?? throw new InvalidOperationException("The entry was not listed by this connection.");

	private static SftpRemoteEntry Entry(ISftpFile file)
		=> new(file.Name, file.FullName, file.IsDirectory, file.IsSymbolicLink, file.Length, file.LastWriteTimeUtc) { Listed = file };
}
