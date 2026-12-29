// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Extensions;

/// <summary>
/// A request for an extension, with what it can work on.
/// </summary>
/// <remarks>
/// <para>
/// A path the extension takes from the data is untrusted: it is resolved with the file system and put to policy before
/// use, which <see cref="ResolvePathAsync"/> does in one step.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 8.
/// </para>
/// </remarks>
public interface ISshSftpExtensionRequest
{
	/// <summary>Gets the packet type.</summary>
	/// <value>200 for an extended request, or one of the handler's own types.</value>
	byte PacketType { get; }

	/// <summary>Gets the data after the extension name, or after the request id for a type of its own.</summary>
	/// <value>Untrusted; valid until the handler's task completes.</value>
	ReadOnlyMemory<byte> Data { get; }

	/// <summary>Resolves a path and checks that the user may use it so.</summary>
	/// <param name="path">A path of the client.</param>
	/// <param name="followFinalLink">
	/// Whether a last part that is a link is resolved too. It is not for an operation on the link itself.
	/// </param>
	/// <param name="access">What it is used for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the resolved path, which is the one policy was asked about: with
	/// <paramref name="followFinalLink"/> the target of a last link, without it the path of the link.
	/// </returns>
	/// <exception cref="SshSftpException">Thrown when the user may not.</exception>
	ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, SshSftpAccessModes access, CancellationToken cancellationToken = default);

	/// <summary>Finds an open file of the session.</summary>
	/// <remarks>
	/// <para>
	/// The file does what <paramref name="access"/> names, and disposing of it leaves the handle of the client open.
	/// </para>
	/// </remarks>
	/// <param name="handle">A handle from the data, which is untrusted.</param>
	/// <param name="access">What it is used for.</param>
	/// <returns>The file.</returns>
	/// <exception cref="SshSftpException">
	/// Thrown when no open file has the handle, or it was not opened for that use.
	/// </exception>
	ISshSftpFile GetFile(ReadOnlySpan<byte> handle, SshSftpAccessModes access);

	/// <summary>Gets the file system of the session, for what takes a resolved path.</summary>
	/// <remarks>
	/// <para>
	/// A call resolves its paths and asks the path policies, as a request of the client does, and throws
	/// <see cref="SshSftpException"/> when the user may not.
	/// </para>
	/// </remarks>
	/// <value>The file system.</value>
	ISshSftpFileSystem FileSystem { get; }
}
