// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// A transfer failed part way. The inner exception holds the cause.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpTransferException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpTransferException"/> class.
	/// </summary>
	public SshSftpTransferException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpTransferException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshSftpTransferException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSftpTransferException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshSftpTransferException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the file that failed.</summary>
	/// <value>Its path on the server; empty when the thrower gave none.</value>
	public string RemotePath { get; init; } = string.Empty;

	/// <summary>Gets the length that had arrived when it failed.</summary>
	/// <value>The bytes confirmed from the start of the file without a gap.</value>
	public long ConfirmedLength { get; init; }
}
