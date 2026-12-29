// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// An operation on a key failed.
/// </summary>
/// <remarks>
/// <para>
/// The message names what was concerned, such as a file, a line, a label or a thumbprint, and never holds key
/// material, a passphrase or a PIN.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshKeyException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshKeyException"/> class.
	/// </summary>
	public SshKeyException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshKeyException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshKeyException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshKeyException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshKeyException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets what went wrong.</summary>
	/// <value>The default is <see cref="SshKeyFailure.Unspecified"/>.</value>
	public SshKeyFailure Failure { get; init; }
}
