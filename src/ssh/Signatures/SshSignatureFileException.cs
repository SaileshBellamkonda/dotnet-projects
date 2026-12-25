// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signatures;

/// <summary>
/// A signature file was not accepted.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 sections 4 and 7.
/// </para>
/// </remarks>
public class SshSignatureFileException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshSignatureFileException"/> class.</summary>
	public SshSignatureFileException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshSignatureFileException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshSignatureFileException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshSignatureFileException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshSignatureFileException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets why.</summary>
	/// <value>The reason.</value>
	public SshSignatureFileFailure Failure { get; init; }
}
