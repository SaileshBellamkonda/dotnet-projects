// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Extensions;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// File transfer with a server, over one channel.
/// </summary>
/// <remarks>
/// <para>
/// Paths are the server's, with <c>/</c> between their parts; a relative one starts where the server says. What the
/// server sends is untrusted, names and attributes included. A status of the server throws
/// <see cref="SshSftpException"/>; a named operation the server does not offer throws it with
/// <see cref="SshSftpStatusCode.OperationUnsupported"/> before anything is sent.
/// </para>
/// <para>
/// Calls can be made at the same time, several transfers among them. Cancelling a call sends no further request for it,
/// closes what it opened and leaves the client usable; a request already sent may still take effect.
/// </para>
/// <para>
/// Disposing the client closes its channel and leaves the connection open.
/// </para>
/// <para>
/// A reply that breaks the protocol, such as one for a request that was not sent or a handle longer than 256 bytes,
/// closes the channel and fails each call that waits with <see cref="SshSftpException"/> and
/// <see cref="SshSftpStatusCode.BadMessage"/>.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6; draft-ietf-secsh-filexfer-13 section 8.
/// </para>
/// </remarks>
public interface ISshSftpClient : IAsyncDisposable
{
	/// <summary>Gets the protocol version in use.</summary>
	/// <value>From 3 to 6.</value>
	int Version { get; }

	/// <summary>Gets the extensions the server announced.</summary>
	/// <value>As the server sent them; unknown ones are ignored by the libraries.</value>
	IReadOnlyList<SshSftpExtension> ServerExtensions { get; }

	/// <summary>Turns a path into the absolute one the server uses.</summary>
	/// <param name="path">The path; <c>.</c> for the folder relative paths start from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the path.</returns>
	ValueTask<string> GetRealPathAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Finds the home folder of a user.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 5.
	/// </para>
	/// </remarks>
	/// <param name="userName">The user, or an empty string for the authenticated one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the path.</returns>
	ValueTask<string> GetHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default);

	/// <summary>Gets the attributes of what is at a path.</summary>
	/// <param name="path">The path.</param>
	/// <param name="followFinalLink">Whether a last part that is a link is followed; otherwise the link is described.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the attributes.</returns>
	ValueTask<SshSftpAttributes> GetAttributesAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default);

	/// <summary>Sets attributes.</summary>
	/// <param name="path">The path.</param>
	/// <param name="attributes">The attributes to set.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the server confirmed them.</returns>
	ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default);

	/// <summary>Opens a file.</summary>
	/// <param name="path">The path.</param>
	/// <param name="request">How it is opened.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open file, which the caller disposes.</returns>
	ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default);

	/// <summary>Lists a folder. The handle it opens is closed when the listing ends, also with an error.</summary>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// The entries as the server sends them. A caller checks a name before it builds a local path from it. A name that is
	/// not UTF-8 has <see cref="SshSftpAttributeBits.TranslationError"/> set in its attributes: it does not name the file
	/// as it is, and its bytes are in <see cref="SshSftpAttributes.UntranslatedName"/>.
	/// </returns>
	IAsyncEnumerable<SshSftpEntry> ReadDirectoryAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Removes a file or a link.</summary>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is gone.</returns>
	ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Makes a folder.</summary>
	/// <param name="path">The path.</param>
	/// <param name="attributes">The attributes of the new folder.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the folder exists.</returns>
	ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default);

	/// <summary>Makes a new temporary folder.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 8.
	/// </para>
	/// </remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns its path. The caller removes it.</returns>
	ValueTask<string> CreateTemporaryDirectoryAsync(CancellationToken cancellationToken = default);

	/// <summary>Removes an empty folder.</summary>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is gone.</returns>
	ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Renames.</summary>
	/// <param name="oldPath">The path now.</param>
	/// <param name="newPath">The path afterwards.</param>
	/// <param name="options">The terms; without one that says otherwise it fails when the target exists.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is renamed.</returns>
	ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options = SshSftpRenameOptions.None, CancellationToken cancellationToken = default);

	/// <summary>Reads where a symbolic link points.</summary>
	/// <param name="path">The path of the link.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the target, which is untrusted.</returns>
	ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Makes a symbolic link.</summary>
	/// <param name="linkPath">The path of the new link.</param>
	/// <param name="targetPath">What it points to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the link exists.</returns>
	ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default);

	/// <summary>Makes a further name of a file.</summary>
	/// <param name="newPath">The new name.</param>
	/// <param name="existingPath">The file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the name exists.</returns>
	ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default);

	/// <summary>Gets the room of the file system a path lies in.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 4.
	/// </para>
	/// </remarks>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the room.</returns>
	ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Copies a file on the server, without its data passing through the client.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 6.
	/// </para>
	/// </remarks>
	/// <param name="sourcePath">The file to copy.</param>
	/// <param name="targetPath">The copy.</param>
	/// <param name="overwrite">Whether an existing target is replaced.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the copy exists.</returns>
	ValueTask CopyFileAsync(string sourcePath, string targetPath, bool overwrite = false, CancellationToken cancellationToken = default);

	/// <summary>Sends an extended request, for an extension the libraries do not know.</summary>
	/// <remarks>
	/// <para>
	/// The server has to have announced the name, in its answer to the start or, from version 5, among what it supports.
	/// The reply is handed over as it came: an extended reply, a status of OK, another reply of the protocol or, from
	/// version 4, a packet type of the extension's own. Nothing in it is checked except a status. A handle in it is the
	/// caller's to use; the client closes none. A cancelled request can still reach the server.
	/// </para>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-02 section 8; draft-ietf-secsh-filexfer-13 sections 4 and 5.4.
	/// </para>
	/// </remarks>
	/// <param name="name">The name of the extension, <c>name@domain</c>.</param>
	/// <param name="data">The data after the name. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the reply, whose data the caller reads as untrusted input.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when the name has no <c>@</c>: those names are the IETF's, and such a request could change the session.
	/// </exception>
	/// <exception cref="SshSftpException">
	/// Thrown with a status of the server other than OK, and with <see cref="SshSftpStatusCode.OperationUnsupported"/>,
	/// before anything is sent, when the server has not announced the name.
	/// </exception>
	ValueTask<SshSftpExtensionReply> SendExtensionRequestAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

	/// <summary>Copies a remote file into a stream, with several requests outstanding.</summary>
	/// <param name="remotePath">The file.</param>
	/// <param name="destination">
	/// Receives the data and stays the caller's. To resume it has to be readable and seekable: what it holds is taken as
	/// the start of the file, once compared as <see cref="SshSftpTransferOptions.Resume"/> says.
	/// </param>
	/// <param name="options">The terms, or <see langword="null"/> for the defaults.</param>
	/// <param name="progress">Told how far the transfer is, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the length of the file.</returns>
	/// <exception cref="SshSftpTransferException">
	/// Thrown when a request fails, when a destination to resume is longer than the file, when the file ends before the
	/// size the server gave, when it is longer than <see cref="SshSftpTransferOptions.MaximumDownloadSize"/>, and when as
	/// many replies in a row as <see cref="SshSftpClientOptions.EmptyReplyLimit"/> carry no data and no end of file.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown, before anything is sent, when the destination cannot be written, or to resume not read and sought.
	/// </exception>
	ValueTask<long> DownloadAsync(string remotePath, Stream destination, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default);

	/// <summary>Copies a stream into a remote file, with several requests outstanding.</summary>
	/// <remarks>
	/// <para>
	/// The file is written where it is: unless the transfer resumes it is truncated as it is opened, so a transfer that
	/// fails or is cancelled leaves it incomplete and what it held before is gone.
	/// </para>
	/// <para>
	/// Specification: none (GoldBull design).
	/// </para>
	/// </remarks>
	/// <param name="source">
	/// The data, which stays the caller's. To resume it has to be seekable: the transfer starts at the size of the remote
	/// file, once that part is compared as <see cref="SshSftpTransferOptions.Resume"/> says.
	/// </param>
	/// <param name="remotePath">The file, which is replaced unless the transfer resumes.</param>
	/// <param name="options">The terms, or <see langword="null"/> for the defaults.</param>
	/// <param name="progress">Told how far the transfer is, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the length of the file.</returns>
	/// <exception cref="SshSftpTransferException">
	/// Thrown when a request fails, when a remote file to resume is longer than the source, and when the server does not
	/// confirm that it closed the file.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown, before anything is sent, when the source cannot be read, or to resume not sought.
	/// </exception>
	ValueTask<long> UploadAsync(Stream source, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default);

	/// <summary>Copies a remote folder and what is in it to a local one.</summary>
	/// <remarks>
	/// <para>
	/// Several files move at once, up to <see cref="SshSftpTransferOptions.MaximumParallelFiles"/>. Each is written under
	/// its name followed by <c>.sftp-part</c>, a very long name under a hash of it followed by that, and renamed when it is
	/// whole, so a name with that end is never a whole file:
	/// the server's names with it are passed over. To resume, such a file is continued, and a whole file is kept only when
	/// the server can check that it is the same. Devices, sockets and other special files of the server are passed over.
	/// A local link is looked for before a file is opened and again after; a program that changes the folder while the
	/// transfer runs can still get between a check and the use of a path.
	/// </para>
	/// <para>
	/// Specification: none (GoldBull design).
	/// </para>
	/// </remarks>
	/// <param name="remotePath">The folder on the server.</param>
	/// <param name="localPath">
	/// The local folder. Nothing is written outside it, whatever names the server sends and whatever is already in it: a
	/// symbolic link or junction under it is never written through, whatever the options say.
	/// </param>
	/// <param name="options">The terms, or <see langword="null"/> for the defaults.</param>
	/// <param name="progress">
	/// Told how far each file is, or <see langword="null"/>. Calls for different files can overlap.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the folder is copied.</returns>
	/// <exception cref="SshSftpTransferException">
	/// Thrown when a request fails, when a file or folder would be written through a local link, when the tree is deeper
	/// or has more entries than the options allow, and when the server sends a name with a separator, a backslash or a
	/// drive prefix, an absolute one, one it could not translate, one twice, or one of more than 255 bytes, on Windows
	/// characters; on Windows also a name Windows reserves. <c>.</c> and <c>..</c> are passed over. A file longer than
	/// <see cref="SshSftpTransferOptions.MaximumDownloadSize"/> fails too. The first failure stops the transfer.
	/// </exception>
	ValueTask DownloadDirectoryAsync(string remotePath, string localPath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default);

	/// <summary>Copies a local folder and what is in it to the server.</summary>
	/// <remarks>
	/// <para>
	/// Several files move at once, up to <see cref="SshSftpTransferOptions.MaximumParallelFiles"/>. Each is written under
	/// its name followed by <c>.sftp-part</c>, a very long name under a hash of it followed by that, and renamed when it is
	/// whole; local names with that end are passed over.
	/// Versions 3 and 4 cannot rename onto a file, which is therefore removed first: between the two there is no file of
	/// that name. A failure to rename says where the new content is, and leaves it there. To resume, a part is continued,
	/// and a whole file is kept only when the server can check that it is the same.
	/// </para>
	/// <para>
	/// A local file of no length, which a named pipe, a socket and a device are too, is made empty on the server without
	/// being opened. A local link is looked for before a file is opened and again after; a program that changes the folder
	/// while the transfer runs can still get between a check and the use of a path, and one that puts a named pipe there
	/// can keep that file waiting.
	/// </para>
	/// <para>
	/// Specification: none (GoldBull design).
	/// </para>
	/// </remarks>
	/// <param name="localPath">The local folder.</param>
	/// <param name="remotePath">The folder on the server.</param>
	/// <param name="options">The terms, or <see langword="null"/> for the defaults.</param>
	/// <param name="progress">
	/// Told how far each file is, or <see langword="null"/>. Calls for different files can overlap.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the folder is copied.</returns>
	/// <exception cref="SshSftpTransferException">
	/// Thrown when a request fails, and when the tree is deeper or has more entries than the options allow.
	/// </exception>
	/// <exception cref="DirectoryNotFoundException">Thrown when there is no folder at the local path.</exception>
	ValueTask UploadDirectoryAsync(string localPath, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default);
}
