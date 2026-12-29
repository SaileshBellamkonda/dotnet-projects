// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>What a handle stands for: an open file or an open folder.</summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.7; draft-ietf-secsh-filexfer-13 section 8.1.1.3.
/// </para>
/// </remarks>
internal abstract class SshSftpServerHandle(string path) : IAsyncDisposable
{
	/// <summary>Gets the resolved path it was opened with.</summary>
	public string Path { get; } = path;

	public abstract ValueTask DisposeAsync();
}

/// <summary>An open file, with the access it was opened for.</summary>
internal sealed class SshSftpServerFileHandle(string path, ISshSftpFile file, SshSftpAccessModes access, SshSftpOpenOptions options) : SshSftpServerHandle(path)
{
	public ISshSftpFile File { get; } = file;

	/// <summary>Gets what the client asked for and the policies allowed, which is all the handle does.</summary>
	public SshSftpAccessModes Access { get; } = access;

	/// <summary>Gets a value that says whether it was opened as text, which is read and written in sequence.</summary>
	public bool Text { get; } = (options & SshSftpOpenOptions.Text) != 0;

	/// <summary>Gets a value that says whether every write goes to the end.</summary>
	public bool Appends { get; } = (options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0;

	/// <summary>Gets or sets where text is read and written next.</summary>
	public long Position { get; set; }

	/// <summary>Gets or sets what measures the reads and writes, from the first one on.</summary>
	public SshSftpServerTransfer? Transfer { get; set; }

	public override ValueTask DisposeAsync() => File.DisposeAsync();
}

/// <summary>An open folder and how far its listing has come.</summary>
internal sealed class SshSftpServerFolderHandle(string path, ISshSftpDirectory folder) : SshSftpServerHandle(path)
{
	private IAsyncEnumerator<SshSftpEntry>? _entries;

	/// <summary>Gets or sets a value that says whether the listing is at its end.</summary>
	public bool Ended { get; set; }

	/// <summary>Gets or sets a value that says whether the listing failed, so that it cannot go on.</summary>
	public bool Failed { get; set; }

	public IAsyncEnumerator<SshSftpEntry> Entries(CancellationToken cancellationToken) =>
		_entries ??= folder.ReadEntriesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);

	public override async ValueTask DisposeAsync()
	{
		await using (folder.ConfigureAwait(false))
		{
			if (_entries is not null)
			{
				await _entries.DisposeAsync().ConfigureAwait(false);
			}
		}
	}
}
