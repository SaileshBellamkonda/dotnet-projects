// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.FileSystem;

/// <summary>
/// The files of one session. A server reaches files through this and no other way.
/// </summary>
/// <remarks>
/// <para>
/// Paths are absolute in the file system's own name space, with <c>/</c> between their parts. It can be a folder of a
/// disk, a database or anything else.
/// </para>
/// <para>
/// Confinement and links are this object's duty, since only it knows what a link leads to. The server first passes a
/// path as the client gave it, made absolute, to <see cref="ResolvePathAsync"/>, which resolves links and <c>..</c> and
/// refuses a path that leaves what the user may reach. Every other member is given only such resolved paths, apart from
/// the target of a new symbolic link. No member follows a link: it fails when a part of its path has become one since it
/// was resolved, or leads outside. A last part that is a link is the thing operated on.
/// </para>
/// <para>
/// Policy is the server's duty: it asks about the resolved path before it calls. Members can be called at the same time.
/// A member that fails throws <see cref="SshSftpException"/> with the status the client gets.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9; draft-ietf-secsh-filexfer-13 section 13.
/// </para>
/// </remarks>
public interface ISshSftpFileSystem : IAsyncDisposable
{
	/// <summary>Gets the folder relative paths start from.</summary>
	/// <value>A resolved path.</value>
	string HomeDirectory { get; }

	/// <summary>Gets the folder temporary folders are made in.</summary>
	/// <value>A resolved path.</value>
	string TemporaryDirectory { get; }

	/// <summary>Turns a path of the client into the path that is used.</summary>
	/// <param name="path">An absolute path, which can hold <c>.</c> and <c>..</c> and go through links. It is untrusted.</param>
	/// <param name="followFinalLink">
	/// Whether a last part that is a link is resolved too. It is not for operations on the link itself.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the resolved path. The last part need not exist. It is what policy
	/// is asked about: with <paramref name="followFinalLink"/> the target of a last link, so that a rule about the target
	/// applies; without it, for an operation on a link itself such as removing, renaming or reading it, the path of the
	/// link, and nothing is asked about what it points to.
	/// </returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.PermissionDenied"/> when the path leaves what the user may reach.
	/// </exception>
	ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default);

	/// <summary>Finds the home folder of a user.</summary>
	/// <param name="userName">The user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the path, or <see langword="null"/> when there is none.</returns>
	ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default);

	/// <summary>Opens a file.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="request">How it is opened.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open file, which the server disposes.</returns>
	ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default);

	/// <summary>Opens a folder for listing.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open folder, which the server disposes.</returns>
	ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Gets the attributes of what is at a path, of a link when it is one.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the attributes.</returns>
	ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Sets attributes. A failure part way is reported and nothing is rolled back.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="attributes">The attributes to set; a size truncates or extends the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when they are set.</returns>
	ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default);

	/// <summary>Removes a file or a link, never a folder.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is gone.</returns>
	ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Makes a folder; fails when the path exists.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="attributes">The attributes of the new folder.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the folder exists.</returns>
	ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default);

	/// <summary>Removes an empty folder.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is gone.</returns>
	ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Renames; without an option that says otherwise it fails when the target exists.</summary>
	/// <param name="oldPath">A resolved path.</param>
	/// <param name="newPath">A resolved path.</param>
	/// <param name="options">The terms of the rename.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is renamed.</returns>
	ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default);

	/// <summary>Reads where a symbolic link points.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the target as the link holds it.</returns>
	ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Makes a symbolic link.</summary>
	/// <param name="linkPath">A resolved path of the new link.</param>
	/// <param name="targetPath">
	/// What the link points to, as the client gave it and not resolved. Resolution refuses it later when it leads
	/// outside.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the link exists.</returns>
	ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default);

	/// <summary>Makes a further name of a file.</summary>
	/// <param name="newPath">A resolved path of the new name.</param>
	/// <param name="existingPath">A resolved path of the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the name exists.</returns>
	ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default);

	/// <summary>Gets the room of the file system a path lies in.</summary>
	/// <param name="path">A resolved path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the room, the user's quota included.</returns>
	ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default);
}
