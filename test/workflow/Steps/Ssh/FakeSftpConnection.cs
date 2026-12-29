// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>Stands in for a connected SFTP server, so that a test decides what it says.</summary>
/// <remarks>The canonical name of a folder is <see cref="ROOT"/> followed by the path it was asked for, unless a test says otherwise.</remarks>
internal sealed class FakeSftpConnection : ISftpConnection
{
	/// <summary>The folder a relative path starts from on the fake server.</summary>
	internal const string ROOT = "/srv/";

	internal static readonly DateTime WRITTEN = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

	/// <summary>Gets what <see cref="FindAsync"/> answers for a path; a path that is not here leads to nothing.</summary>
	public Dictionary<string, SftpRemoteEntry> Paths { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets what a folder holds. It is enumerated only as far as the step reads.</summary>
	public Func<string, IEnumerable<SftpRemoteEntry>> Folder { get; set; } = static _ => [];

	/// <summary>Gets or sets an error that every request answers with.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Gets the folders that were listed, in order.</summary>
	public List<string> Listed { get; } = [];

	/// <summary>Gets how many entries the step has taken from the server.</summary>
	public int Read { get; private set; }

	public bool Disposed { get; private set; }

	/// <summary>Builds a file of a folder, or a folder or a link with the flags.</summary>
	public static SftpRemoteEntry Entry(string folder, string name, long size = 0, bool isDirectory = false, bool isLink = false)
		=> new(name, $"{Canonical(folder)}/{name}", isDirectory, isLink, size, WRITTEN);

	/// <summary>The canonical name of a path on this server.</summary>
	public static string Canonical(string path) => $"{ROOT}{path.Trim('/')}".TrimEnd('/');

	public static SftpRemoteEntry Directory(string folder, string name) => Entry(folder, name, 4096, isDirectory: true);

	public Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return Failure is null
			? Task.FromResult(Paths.GetValueOrDefault(path) is { } found ? found with { FullName = Canonical(path) } : null)
			: Task.FromException<SftpRemoteEntry?>(Failure);
	}

	public Task DeleteAsync(SftpRemoteEntry listed, CancellationToken cancellationToken) => throw new NotSupportedException();

	public Task RenameAsync(SftpRemoteEntry listed, string destination, CancellationToken cancellationToken) => throw new NotSupportedException();

	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

	public async IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await Task.Yield();
		Listed.Add(path);
		foreach (SftpRemoteEntry entry in Folder(path))
		{
			cancellationToken.ThrowIfCancellationRequested();
			Read++;
			yield return entry;
		}
	}

	public void Dispose() => Disposed = true;
}
