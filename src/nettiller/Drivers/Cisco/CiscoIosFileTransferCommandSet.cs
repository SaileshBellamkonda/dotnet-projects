// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The file transfer hooks of a Cisco IOS family device (<c>cisco_ios</c>, shared by IOS XE and the IOS wireless controller).
/// </summary>
/// <remarks>
/// <para>
/// Every question about the device is one command whose reply is read as text: <c>dir</c> names the file system, <c>dir &lt;path&gt;</c> tells whether a file exists and how large it is,
/// <c>dir &lt;file system&gt;</c> tells how much room is left, <c>verify /md5 &lt;path&gt;</c> computes the digest, and <c>delete /force &lt;path&gt;</c> removes a file without a confirmation. The shape of a listing is the one the Cisco guide "Working with the Flash File
/// System" (Catalyst 3850 System Management Configuration Guide) shows: a banner line <c>Directory of flash:/</c>, one row per file with an index, the permissions, the size, the date, the time, and the name, and a footer
/// that gives the total and the free space. A listing reads, for example:
/// </para>
/// <code>
/// Directory of flash:/
///
///     1  -rw-  123456  Jan  1 2024 00:00:00 +00:00  image.bin
///
/// 1651507200 bytes total (1200000000 bytes free)
/// </code>
/// <para>
/// The digest comes as <c>verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdef</c> (Cisco, "MD5 File Validation"), after progress characters that are not part of the answer. The upload is not staged: the
/// file goes straight to its destination, and a file that fails its digest check is removed with <c>delete /force</c>.
/// </para>
/// </remarks>
internal sealed partial class CiscoIosFileTransferCommandSet : FileTransferCommandSet
{
	/// <summary>The characters that are refused in a remote path: wild cards (a pattern would make <c>delete /force</c> remove several files), the help key, the output modifier, and the characters that a shell or a script around the command line would take for syntax.</summary>
	private const string REFUSED_PATH_CHARACTERS = "*?|;&$`'\"\\<>!";

	/// <inheritdoc/>
	public override string Name => "cisco_ios";

	/// <inheritdoc/>
	public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Md5;

	/// <inheritdoc/>
	/// <remarks>There is none: the device names the file system it works in, so the transfer asks it with <see cref="DetectFileSystemAsync"/>.</remarks>
	public override string? DefaultFileSystem => null;

	/// <inheritdoc/>
	/// <exception cref="DeviceFileTransferException">Thrown when the name is not a device name followed by a colon and, optionally, a directory path.</exception>
	public override void ValidateFileSystem(string fileSystem)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		if (!IsFileSystemName(fileSystem))
		{
			throw Fail("The file system name is not valid for this device.");
		}
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceFileTransferException">Thrown when the path is empty, or contains a control character, white space, or a character that the command line of the device treats specially.</exception>
	public override void ValidateRemotePath(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		if (remotePath.Length == 0)
		{
			throw Fail("The remote path is empty.");
		}

		RejectUnsafeCharacters(remotePath);
	}

	/// <inheritdoc/>
	/// <remarks>The file system is the device name and the colon at the start of the path, such as <c>flash:</c>; the path within it loses one leading slash. A path with no device name has no file system.</remarks>
	public override RemoteLocation Split(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		int colon = remotePath.IndexOf(':', StringComparison.Ordinal);
		if (colon < 1 || !IsDeviceName(remotePath.AsSpan(0, colon)))
		{
			return new RemoteLocation(null, remotePath);
		}

		string path = remotePath[(colon + 1)..];
		return new RemoteLocation(remotePath[..(colon + 1)], path.StartsWith('/') ? path[1..] : path);
	}

	/// <inheritdoc/>
	public override string Join(string fileSystem, string path)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(path);

		return fileSystem.Length == 0 ? path : $"{fileSystem.TrimEnd('/')}/{path.TrimStart('/')}";
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The session is asked for its mode first, because a device lists its files in privileged mode only. Then one <c>dir</c> is sent and the name is taken from the banner of the listing (see <see cref="ReadFileSystem"/>).
	/// A reply that rejects the command (see <see cref="IsRejected"/>) fails.
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the session is not in privileged mode, when the device rejects <c>dir</c>, or when its reply gives no usable file system.</exception>
	public override async Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		if (!await session.IsEnabledAsync(cancellationToken).ConfigureAwait(false))
		{
			throw Fail("The device file system can only be detected in privileged mode, and the session is not in it.");
		}

		string listing = await RunAsync(session, "dir", null, cancellationToken).ConfigureAwait(false);
		return IsRejected(listing) ? throw Fail("The device rejected the command that lists its file system.") : ReadFileSystem(listing);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Sends <c>dir &lt;path&gt;</c>. Only the report of a missing file for this path answers "no" (see <see cref="IsMissingFileReply"/>), and only a listing with a row for the file answers "yes" (see
	/// <see cref="FindRow"/>). Every other reply is a failure, so a command that the device refused never lets an upload replace a file.
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the path names no file or is refused, or when the reply is neither answer.</exception>
	public override async Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		string command = Compose("dir", fullPath);
		string name = RequireFileName(fullPath);
		string reply = await RunAsync(session, command, null, cancellationToken).ConfigureAwait(false);
		if (IsMissingFileReply(reply, fullPath))
		{
			return false;
		}

		return FindRow(reply, name) is null ? throw Fail("The device did not report whether the file exists.") : true;
	}

	/// <inheritdoc/>
	/// <remarks>Sends <c>dir &lt;path&gt;</c> and reads the size column of the row of the file (see <see cref="FindRow"/>).</remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the path names no file or is refused, or when the reply has no row for the file with a size in plain digits.</exception>
	public override async Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		string command = Compose("dir", fullPath);
		string name = RequireFileName(fullPath);
		string reply = await RunAsync(session, command, null, cancellationToken).ConfigureAwait(false);

		string[]? row = FindRow(reply, name);
		return row is not null && long.TryParse(row[SIZE_COLUMN], NumberStyles.None, CultureInfo.InvariantCulture, out long size)
			? size
			: throw Fail("The listing of the file shows no size for it.");
	}

	/// <inheritdoc/>
	/// <remarks>Sends <c>dir &lt;file system&gt;</c> and reads the free space of the summary line (see <see cref="ReadFreeSpace"/>). The file name is not used: the room belongs to the file system.</remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the file system name is not valid, or when the listing has no summary line with a readable figure.</exception>
	public override async Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(fileSystem);

		ValidateFileSystem(fileSystem);
		string reply = await RunAsync(session, $"dir {fileSystem}", null, cancellationToken).ConfigureAwait(false);
		return ReadFreeSpace(reply);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Sends <c>verify /md5 &lt;path&gt;</c>. The echo of the command has the read timeout of the session; the digest then has <see cref="FileTransferCommandSet.HashTimeout"/>, counted from the write, however
	/// far apart the progress characters arrive (see <see cref="ReadDigest"/>).
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">Thrown when the reply holds no 32-digit hexadecimal digest for the path.</exception>
	public override async Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		string command = Compose("verify /md5", fullPath);
		string reply = await RunAsync(session, command, HashTimeout, cancellationToken).ConfigureAwait(false);
		return ReadDigest(reply, fullPath);
	}

	/// <inheritdoc/>
	/// <remarks>Sends <c>delete /force &lt;path&gt;</c>, which asks for no confirmation. Whatever the device prints is ignored: a file that is already gone, a refusal, and a command error all return normally, because the caller removes a file it created on a failure path and reports the first failure itself.</remarks>
	public override async Task DeleteFileAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		_ = await RunAsync(session, Compose("delete /force", fullPath), null, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Refuses a path that holds a control character, white space or a character of <see cref="REFUSED_PATH_CHARACTERS"/>.</summary>
	/// <param name="remotePath">The remote path.</param>
	/// <exception cref="DeviceFileTransferException">The path holds such a character.</exception>
	private static void RejectUnsafeCharacters(string remotePath)
	{
		RejectControlCharacters(remotePath, "remote path");
		foreach (char c in remotePath)
		{
			if (char.IsWhiteSpace(c) || REFUSED_PATH_CHARACTERS.Contains(c, StringComparison.Ordinal))
			{
				throw Fail("The remote path contains a character that the device command line does not accept in a file name.");
			}
		}
	}

	/// <summary>Builds a command line from a command and a path, refusing a path that <see cref="ValidateRemotePath"/> refuses.</summary>
	/// <param name="command">The fixed command text.</param>
	/// <param name="fullPath">The full remote path.</param>
	/// <returns>The command line.</returns>
	/// <exception cref="ArgumentException"><paramref name="fullPath"/> is empty or white space.</exception>
	/// <exception cref="DeviceFileTransferException"><paramref name="fullPath"/> contains a control character, white space, or a character that the command line of the device treats specially.</exception>
	private static string Compose(string command, string fullPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
		RejectUnsafeCharacters(fullPath);
		return $"{command} {fullPath}";
	}
}
