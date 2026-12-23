// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The built-in file system of a server: a folder of the local disk that no path and no link leads out of.
/// </summary>
/// <remarks>
/// <para>
/// The folder is <c>/</c> to the client and the home folder of the user. A link that starts at <c>/</c> and is made by
/// a client leads there too, and no path of the host is told to a client. Files are made and read as the account of the
/// server process; a file or folder made without a mode is for that account alone, and a set-user-id or set-group-id
/// bit on a file is refused. Only regular files are opened.
/// </para>
/// <para>
/// One folder is served to every user, or one for each user. A quota counts the whole folder a user is served, so where
/// users share one, each user's count holds what all of them put there. A quota for each user needs a folder for each.
/// </para>
/// <para>
/// It runs on Linux, on x64 and Arm64 with <c>/proc</c>, and on Windows. On Windows a part of a path that is a reserved
/// device name, holds <c>:</c> or <c>\</c> or ends in a dot or a space is refused; the owner write permission sets or
/// clears the read-only attribute, the other permission bits are ignored and a change of owner or group is not
/// supported.
/// </para>
/// <para>
/// The byte range locks of version 6 it grants are advisory ones, kept among the sessions of one provider; no other
/// program of the host sees them. A mandatory lock and a lock of an open are refused as unsupported.
/// </para>
/// <para>
/// A hard link that another program put below the folder is a file of the folder, and a folder mounted below it is
/// served. A symbolic link a client makes can name a place outside for other programs of the host; the server itself
/// refuses to follow it there.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.2 and 9.
/// </para>
/// </remarks>
public sealed class SshSftpLocalFileSystemProvider : ISshSftpFileSystemProvider
{
	private readonly Func<ISshConnection, string> _rootOf;
	private readonly SshSftpLockTable _locks = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpLocalFileSystemProvider"/> class that serves one folder to
	/// every user.
	/// </summary>
	/// <param name="rootDirectory">The folder, which has to exist. A link on the way to it is followed once, here.</param>
	/// <exception cref="ArgumentException">Thrown when the folder is not a full path to an existing folder.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than those named above.</exception>
	public SshSftpLocalFileSystemProvider(string rootDirectory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
		DemandSystem();

		if (!IsFolder(rootDirectory))
		{
			throw new ArgumentException("The root has to be a full path to an existing folder.", nameof(rootDirectory));
		}

		string root = Canonical(rootDirectory);
		_rootOf = _ => root;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpLocalFileSystemProvider"/> class that serves each user a folder
	/// of their own.
	/// </summary>
	/// <param name="rootDirectoryOfUser">
	/// Gives the folder of a user name, as a full path to a folder that exists. It is asked for each session. A user name
	/// can hold path separators and <c>..</c>, so it must not be put into a path unchecked.
	/// </param>
	/// <exception cref="PlatformNotSupportedException">Thrown on a system other than those named above.</exception>
	public SshSftpLocalFileSystemProvider(Func<string, string> rootDirectoryOfUser)
	{
		ArgumentNullException.ThrowIfNull(rootDirectoryOfUser);
		DemandSystem();

		_rootOf = connection =>
		{
			string userName = connection.UserName ?? throw new InvalidOperationException("The connection has no user.");
			string root = rootDirectoryOfUser(userName);

			return !string.IsNullOrWhiteSpace(root) && IsFolder(root)
				? Canonical(root)
				: throw new InvalidOperationException("The folder of a user has to be a full path to an existing folder.");
		};
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">
	/// Thrown when users have folders of their own and the connection has no user, or the user's folder is not one.
	/// </exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the file system, which owns the disk.")]
	public ValueTask<ISshSftpFileSystem> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default)
	{
		string root = _rootOf(connection);
		ISshSftpDisk disk = OperatingSystem.IsWindows() ? new SshSftpWindowsDisk(root)
			: OperatingSystem.IsLinux() ? new SshSftpLinuxDisk(root)
			: throw new PlatformNotSupportedException("The built-in SFTP file system runs on Linux and Windows.");

		return ValueTask.FromResult<ISshSftpFileSystem>(new SshSftpLocalFileSystem(disk, _locks, connection?.UserName ?? string.Empty));
	}

	private static bool IsFolder(string rootDirectory) => Path.IsPathFullyQualified(rootDirectory) && Directory.Exists(rootDirectory);

	private static void DemandSystem()
	{
		if (OperatingSystem.IsLinux())
		{
			SshSftpLinux.DemandSupport();
		}
		else if (!OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("The built-in SFTP file system runs on Linux and Windows.");
		}
	}

	// The folder with every link on the way to it followed.
	private static string Canonical(string rootDirectory) =>
		OperatingSystem.IsWindows() ? SshSftpWindowsDisk.Canonical(rootDirectory)
		: OperatingSystem.IsLinux() ? SshSftpLinuxDisk.Canonical(rootDirectory)
		: throw new PlatformNotSupportedException("The built-in SFTP file system runs on Linux and Windows.");
}
