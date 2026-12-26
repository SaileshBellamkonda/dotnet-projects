// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9; draft-ietf-secsh-filexfer-13 sections 5.4 and 8. The
// folder of the disk is "/". Every member takes resolved paths only and checks that it was given one.
internal sealed partial class SshSftpLocalFileSystem(ISshSftpDisk disk, SshSftpLockTable locks, string user)
	: ISshSftpFileSystem, ISshSftpDeclaredSupport, ISshSftpPassedFolders, ISshSftpDescribing
{
	private const string ROOT = "/";

	// The advisory locks: each combination with the advisory flag, beside no lock at all.
	private const ushort ADVISORY_LOCKS = 0xFE01;

	// Terms of an open a local disk has no way to keep, and those that go around access lists.
	private const SshSftpOpenOptions UNKEPT = SshSftpOpenOptions.Text | SshSftpOpenOptions.BlockRead | SshSftpOpenOptions.BlockWrite
		| SshSftpOpenOptions.BlockDelete | SshSftpOpenOptions.BlockAdvisory | SshSftpOpenOptions.AccessAuditAlarmInfo
		| SshSftpOpenOptions.Backup | SshSftpOpenOptions.BackupStream | SshSftpOpenOptions.OverrideOwner;

	public SshSftpSupport Support => new(
		disk.SettableAttributes,
		0,
		SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend | SshSftpOpenOptions.Text | SshSftpOpenOptions.NoFollow
			| SshSftpOpenOptions.DeleteOnClose,
		// An open locks against the programs of the host too, which cannot be promised.
		1,
		ADVISORY_LOCKS);

	/// <summary>Gets the start folder: the home of an account, or the root of a folder that is served.</summary>
	public string HomeDirectory { get; private set; } = ROOT;

	public string TemporaryDirectory => HomeDirectory;

	public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<string?>(HomeDirectory);

	/// <summary>Starts relative paths in a folder, where it is there and can be reached; otherwise they stay at the root.</summary>
	/// <param name="folder">A full path, or <see langword="null"/>.</param>
	public void StartIn(string? folder)
	{
		if (folder is not ['/', ..])
		{
			return;
		}

		try
		{
			string resolved = Walk(new Stack<string>(Split(folder).Reverse()), followFinalLink: true, passed: null, CancellationToken.None);

			if (disk.Find(Names(resolved))?.Attributes.Type == SshSftpFileType.Directory)
			{
				HomeDirectory = resolved;
			}
		}
		catch (Exception exception) when (exception is SshSftpException or IOException or UnauthorizedAccessException)
		{
			// As a shell starts at the root when the home cannot be entered.
		}
	}

	public async ValueTask<SshSftpEntry> DescribeAsync(string path, bool followFinalLink, CancellationToken cancellationToken)
	{
		string resolved = followFinalLink ? await ResolvePathAsync(path, followFinalLink: true, cancellationToken).ConfigureAwait(false) : path;

		return new SshSftpEntry(resolved, await GetAttributesAsync(resolved, cancellationToken).ConfigureAwait(false));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the file, which owns the handle.")]
	public ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if ((request.Options & UNKEPT) != 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}

		string[] names = Below(path);
		SafeFileHandle file = disk.Open(names, request);

		return ValueTask.FromResult<ISshSftpFile>(new SshSftpLocalFile(disk, locks, user, names, file, request));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the folder, which owns the handle.")]
	public ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		string[] names = Names(path);

		return ValueTask.FromResult<ISshSftpDirectory>(new SshSftpLocalFolder(disk, names, disk.OpenFolder(names)));
	}

	public ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpDiskItem item = disk.Find(Names(path)) ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile);

		return ValueTask.FromResult(item.Attributes);
	}

	public ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attributes);
		disk.Change(Names(path), attributes);

		return ValueTask.CompletedTask;
	}

	public ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
	{
		disk.RemoveFile(Below(path));

		return ValueTask.CompletedTask;
	}

	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attributes);
		string[] names = Names(path);

		if (names.Length == 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.FileAlreadyExists);
		}

		disk.MakeFolder(names, attributes);

		return ValueTask.CompletedTask;
	}

	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		disk.RemoveFolder(Below(path));

		return ValueTask.CompletedTask;
	}

	public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default)
	{
		// Each of the three terms allows the target to go; a disk replaces it in one step.
		disk.Move(Below(oldPath), Below(newPath), replace: options != SshSftpRenameOptions.None);

		return ValueTask.CompletedTask;
	}

	public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		disk.MakeHardLink(Below(newPath), Below(existingPath));

		return ValueTask.CompletedTask;
	}

	public ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(disk.Space(Names(path)));

	public ValueTask DisposeAsync()
	{
		disk.Dispose();

		return ValueTask.CompletedTask;
	}
}
