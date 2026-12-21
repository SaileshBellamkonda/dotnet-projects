// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The base of the failures of the SSH libraries and of the code plugged into them.
/// </summary>
/// <remarks>
/// <para>
/// A plugged-in algorithm or handler throws this type, or one derived from it, to fail an operation on purpose. The
/// message of an exception is for the local side and is never sent to the peer. A message never holds a secret, and
/// text from a peer in it has its control characters escaped.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshException"/> class.
	/// </summary>
	public SshException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the disconnect reason that applies to the failure.</summary>
	/// <value>
	/// Plugged-in code sets it to choose the code the libraries send when the failure ends the connection. The
	/// libraries set it to the code they sent or received. <see langword="null"/> when no code applies, in which case
	/// the libraries use the default of the failing operation.
	/// </value>
	/// <remarks>
	/// Specification: RFC 4253 section 11.1.
	/// </remarks>
	public SshDisconnectReason? DisconnectReason { get; init; }
}
