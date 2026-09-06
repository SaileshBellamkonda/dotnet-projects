// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// The device commands of a file transfer: how to find the file system, check a file, read its size and hash, measure free space, and stage and clean up an upload, using the platform's own commands.
/// </summary>
/// <remarks>
/// <para>
/// A command set is selected by the name a platform descriptor gives (<see cref="PlatformDescriptor.FileTransferPlatform"/>) and is held by the <see cref="DeviceDriverRegistry"/> under its <see cref="Name"/>. A plug-in
/// that supports file transfer for its own platform derives from this class, sets the name on its descriptor, and registers an instance next to the driver, in the same callback:
/// <c>drivers.Add(owner, acmeOsDriver).AddFileTransferCommandSet(new AcmeOsFileTransferCommandSet())</c> (<see cref="DriversBuilderExtensions.AddFileTransferCommandSet"/>). The file channel that carries
/// the bytes is a separate seam (<see cref="IFileTransferProvider"/>). The library holds no command set of its own: a vendor package adds the set of its platforms together with its driver.
/// </para>
/// <para>
/// The transfer uses a command set in this order. Before any connection it checks a request with <see cref="ValidateRemotePath"/>, <see cref="ValidateFileSystem"/> (when the request names a file system) and <see cref="Split"/>;
/// <see cref="Join"/> and <see cref="ValidateChannelPath"/> run at that point too when the file system is already known (named by the request or the path, or <see cref="DefaultFileSystem"/>), otherwise right after
/// <see cref="DetectFileSystemAsync"/> on the open session. The file system is the one the request or the path names, else <see cref="DefaultFileSystem"/>, else the answer of <see cref="DetectFileSystemAsync"/>. An upload asks
/// <see cref="FileExistsAsync"/>, then (when the destination exists and the hash is verified) <see cref="GetRemoteHashAsync"/>, then <see cref="GetFreeSpaceAsync"/>; when <see cref="StagesUploads"/> is
/// <see langword="true"/> it builds the temporary path with <see cref="GetStagingPath"/> and prepares it with <see cref="PrepareStagingAsync"/>, sends the bytes over the file channel, verifies them with
/// <see cref="GetRemoteHashAsync"/>, and moves them into place with <see cref="CommitStagedFileAsync"/>. A download asks <see cref="FileExistsAsync"/>, <see cref="GetFileSizeAsync"/>, and
/// (when verified) <see cref="GetRemoteHashAsync"/>. What an upload created and did not complete is removed with <see cref="DeleteStagedFileAsync"/> or <see cref="DeleteFileAsync"/>.
/// </para>
/// <para>
/// Implementations run commands on an already open, prepared <see cref="DeviceSession"/> (in the privileged mode when the connection has a secret), never interpolate unvalidated text into a command, and report failures as
/// <see cref="DeviceFileTransferException"/> with fixed messages (device output never appears in a message). A reply that the implementation does not recognize is a failure and never "the file is missing": a device
/// that refused a command must not let an upload without <see cref="FileTransferRequest.Overwrite"/> replace a file. The bytes of the file do not travel through these commands: they move over the file channel
/// (<see cref="IFileTransferProvider"/>). The digest <see cref="GetRemoteHashAsync"/> returns is compared, ignoring letter case, with the digest of the content that <see cref="HashAlgorithm"/> names.
/// </para>
/// <para>
/// One instance serves every transfer of every device that names it, possibly at the same time, so an implementation keeps no state of a transfer and is safe for concurrent use. The default hash timeout is 300 seconds:
/// hashing a large image on a device is slow. An implementation overrides the members that are specific to its commands and leaves the rest: the members that stage an upload are used only when
/// <see cref="StagesUploads"/> is <see langword="true"/>, and keep their refusing defaults otherwise.
/// </para>
/// </remarks>
public abstract class FileTransferCommandSet
{
	private static readonly TimeSpan _defaultHashTimeout = TimeSpan.FromSeconds(300);

	/// <summary>Gets the platform name, the value of <see cref="PlatformDescriptor.FileTransferPlatform"/> it answers to.</summary>
	/// <value>A name such as <c>cisco_ios</c>: lower case letters, digits, and underscores, starting with a letter, the form a descriptor accepts for <see cref="PlatformDescriptor.FileTransferPlatform"/>. The registry compares it ordinally.</value>
	public abstract string Name { get; }

	/// <summary>Gets the algorithm of the digest <see cref="GetRemoteHashAsync"/> returns.</summary>
	/// <value>The hash algorithm; the transfer computes the digest of the content with it and compares the two.</value>
	public abstract FileHashAlgorithm HashAlgorithm { get; }

	/// <summary>Gets the file system used when the request names none and the path carries none.</summary>
	/// <value>A file system in the form <see cref="Join"/> takes (the empty string for an absolute path), or <see langword="null"/> to detect it with <see cref="DetectFileSystemAsync"/>.</value>
	public abstract string? DefaultFileSystem { get; }

	/// <summary>Gets how long computing a remote hash may take (hashing a large image is slow and CPU intensive on the device).</summary>
	/// <value>A timeout.</value>
	public virtual TimeSpan HashTimeout => _defaultHashTimeout;

	/// <summary>Gets whether an upload is staged: sent under a temporary name in a private directory next to the destination and moved into place once the copy is complete (and its hash matched, when verification is on).</summary>
	/// <value>
	/// <see langword="true"/> when <see cref="GetStagingPath"/>, <see cref="PrepareStagingAsync"/>, <see cref="CommitStagedFileAsync"/>, and <see cref="DeleteStagedFileAsync"/> are
	/// implemented, so that a failed, cancelled, or timed-out copy, and a copy whose hash does not match (when verification is on), never replaces the file at the destination. With
	/// verification off nothing checks the staged file before it is moved: only a copy that ended in an error is kept out. <see langword="false"/> when the upload goes straight to the destination.
	/// </value>
	public virtual bool StagesUploads => false;

	/// <summary>Validates a file system name before it is used in a command.</summary>
	/// <param name="fileSystem">The file system name.</param>
	/// <exception cref="DeviceFileTransferException">The name contains characters that are not allowed.</exception>
	public abstract void ValidateFileSystem(string fileSystem);

	/// <summary>Validates a remote path before it is used in a command.</summary>
	/// <param name="remotePath">The remote path.</param>
	/// <exception cref="DeviceFileTransferException">The path contains characters that are not allowed (control characters, or characters with meaning to the device CLI).</exception>
	public abstract void ValidateRemotePath(string remotePath);

	/// <summary>Validates a full remote path before it is handed to the file channel, which reads it through the login shell of the account.</summary>
	/// <param name="fullPath">The full remote path (the destination of an upload, the source of a download).</param>
	/// <remarks>The default accepts every path. An implementation refuses a path that cannot be relied on to reach the
	/// server of the file channel unchanged. The provider quotes it for a POSIX shell, and a login shell that reads quotes
	/// differently (fish reads <c>\\</c> and <c>\'</c> inside single quotes as escapes) would open another file than the
	/// one that was checked.</remarks>
	public virtual void ValidateChannelPath(string fullPath) => ArgumentNullException.ThrowIfNull(fullPath);

	/// <summary>Splits a remote path into its file system prefix and the path within it.</summary>
	/// <param name="remotePath">The remote path, already accepted by <see cref="ValidateRemotePath"/>.</param>
	/// <returns>The split path; <see cref="RemoteLocation.FileSystem"/> is <see langword="null"/> when the path names none.</returns>
	public abstract RemoteLocation Split(string remotePath);

	/// <summary>Builds the full remote path from a file system and a path.</summary>
	/// <param name="fileSystem">The file system, or an empty string for an absolute path.</param>
	/// <param name="path">The path within the file system.</param>
	/// <returns>The full remote path, as used in commands and in the SCP request.</returns>
	public abstract string Join(string fileSystem, string path);

	/// <summary>Detects the device file system, asked only when neither the request, the path, nor <see cref="DefaultFileSystem"/> names one.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file system.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken);

	/// <summary>Checks whether a file exists on the device.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="fullPath">The full remote path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the file exists.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken);

	/// <summary>Reads the size of a remote file.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="fullPath">The full remote path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the size in bytes.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken);

	/// <summary>Reads the free space of the file system that holds a path.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="fileSystem">The file system.</param>
	/// <param name="fullPath">The full remote path of the file to be written.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the free space in bytes; an upload goes on only when it is greater than the size of the file.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken);

	/// <summary>Computes the hash of a remote file on the device.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="fullPath">The full remote path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the hexadecimal digest as printed by the device.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken);

	/// <summary>Builds the temporary path a staged upload is sent to: inside a staging directory that is a sibling of the destination, so that moving the file into place stays on one file system.</summary>
	/// <param name="path">The destination path, in the form the transfer uses (within the file system, or absolute).</param>
	/// <param name="token">A unique token made of letters and digits.</param>
	/// <returns>A path in the same form as <paramref name="path"/>, inside a directory next to it that <see cref="PrepareStagingAsync"/> creates and that no other file uses.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform does not stage uploads (<see cref="StagesUploads"/> is <see langword="false"/>).</exception>
	public virtual string GetStagingPath(string path, string token) =>
		throw new DeviceUnsupportedException("This platform does not stage uploads.");

	/// <summary>Creates what a staged file needs before SCP can write it: a private directory that only the transfer's account can enter.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="stagedFullPath">The full remote path of the staged file, as <see cref="GetStagingPath"/> built it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task"/> that completes when the directory exists. The staged file is sent with the SCP header mode <c>0600</c>, and the directory is private as well, so no other account can
	/// reach the new content of an overwritten file while it is copied, hashed, and given its final mode, whatever mode the server creates the file with. A name that is
	/// already taken is an error: the directory is never adopted. The task fails when the device could not create the directory.
	/// </returns>
	/// <exception cref="DeviceUnsupportedException">The platform does not stage uploads.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public virtual Task PrepareStagingAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken) =>
		throw new DeviceUnsupportedException("This platform does not stage uploads.");

	/// <summary>Moves a staged file over the destination in one step, replacing whatever the destination held; the caller has verified the file first when it verifies at all.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="stagedFullPath">The full remote path of the staged file.</param>
	/// <param name="fullPath">The full remote path of the destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that completes when the file is in place and returns what became of the permissions of the replaced file. Carrying them
	/// over is best effort and never fails the move: the moved file is a new file, so without it a destination of mode <c>0755</c> would come back
	/// as <c>0600</c>, the mode the staged file was sent with. The owner, the group, extended attributes, and ACLs of the replaced file are not carried over.
	/// </returns>
	/// <remarks>
	/// <para>Once the file is in place the staging directory is removed, best effort: a directory that stays behind is empty and private, and never fails the move.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	/// <exception cref="DeviceFileTransferException">The device could not move the file; the destination is then unchanged.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform does not stage uploads.</exception>
	public virtual Task<StagedFilePermissions> CommitStagedFileAsync(DeviceSession session, string stagedFullPath, string fullPath, CancellationToken cancellationToken) =>
		throw new DeviceUnsupportedException("This platform does not stage uploads.");

	/// <summary>Deletes a staged file and its staging directory (the cleanup of an upload that did not complete), without prompting.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="stagedFullPath">The full remote path of the staged file, as <see cref="GetStagingPath"/> built it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the command was sent; a file or directory that is already gone is not an error, and a directory that is not empty is left alone.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform does not stage uploads.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public virtual Task DeleteStagedFileAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken) =>
		throw new DeviceUnsupportedException("This platform does not stage uploads.");

	/// <summary>Deletes a file the transfer created at a destination that did not exist (a partial or unverified upload), without prompting; a staged file is deleted with <see cref="DeleteStagedFileAsync"/>.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="fullPath">The full remote path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the command was sent; a file that is already gone is not an error.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no command to delete a file.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public virtual Task DeleteFileAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) =>
		throw new DeviceUnsupportedException("This platform has no command to delete a file.");

	/// <summary>Runs a command and returns its output.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="command">The command; every interpolated value must already be validated or quoted.</param>
	/// <param name="readTimeout">The read timeout, or <see langword="null"/> for the session default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The command output.</returns>
	/// <remarks>
	/// <para>
	/// The command is the engine's own text: the caller of a transfer names a path, never a command, so the session writes the command as text of the engine and not as text of a caller. The remote path that the
	/// caller named is part of the line all the same: the command set checks it (<see cref="ValidateRemotePath"/>) before anything is sent, and a rule on the text of a caller has to judge it where the transfer request enters. A command set that
	/// derives from this class and sends its commands through this method gets the same.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	protected static async Task<string> RunAsync(DeviceSession session, string command, TimeSpan? readTimeout, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		CommandResult result = await session.SendEngineCommandAsync(command, new CommandOptions { ReadTimeout = readTimeout }, cancellationToken).ConfigureAwait(false);
		return result.Output;
	}

	/// <summary>Creates the exception for a failed step; the message is fixed text and never carries device output.</summary>
	/// <param name="message">The fixed message.</param>
	/// <returns>The exception to throw.</returns>
	protected static DeviceFileTransferException Fail(string message) => new(message);

	/// <summary>Rejects control characters (line breaks, NUL, escape sequences) that would inject text into an interactive CLI.</summary>
	/// <param name="value">The value.</param>
	/// <param name="description">A fixed description used in the message ("remote path").</param>
	/// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="description"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceFileTransferException">Thrown when the value contains a control character.</exception>
	protected static void RejectControlCharacters(string value, string description)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(description);

		foreach (char c in value)
		{
			if (char.IsControl(c))
			{
				throw Fail($"The {description} contains a control character.");
			}
		}
	}

	/// <summary>Gets the last segment of a path (after the last <c>/</c> or <c>:</c>).</summary>
	/// <param name="path">The path.</param>
	/// <returns>The file name.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	protected static string BaseName(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		int index = path.AsSpan().LastIndexOfAny('/', ':');
		return index < 0 ? path : path[(index + 1)..];
	}
}
