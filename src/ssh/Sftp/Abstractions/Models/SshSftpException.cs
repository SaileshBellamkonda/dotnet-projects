// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// A file operation failed with a status.
/// </summary>
/// <remarks>
/// <para>
/// A server's backend throws it to choose the status the client gets; any other exception is answered with
/// <see cref="SshSftpStatusCode.Failure"/> and without its text. A client's calls throw it for a status of the server.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 7.
/// </para>
/// </remarks>
public sealed class SshSftpException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpException"/> class.
	/// </summary>
	public SshSftpException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshSftpException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshSftpException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the status.</summary>
	/// <value><see cref="SshSftpStatusCode.Failure"/> by default.</value>
	public SshSftpStatusCode Status { get; init; } = SshSftpStatusCode.Failure;

	/// <summary>Gets the owners, groups or access control list entries that the server does not know.</summary>
	/// <value>
	/// The names, as the server sent them, so treat them as untrusted text. Versions 5 and 6 send them with the status for
	/// an unknown principal; the list is empty otherwise.
	/// </value>
	public IReadOnlyList<string> UnknownPrincipals { get; init; } = [];
}
