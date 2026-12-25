// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The connection has ended, so the operation cannot complete.
/// </summary>
/// <remarks>
/// <para>
/// Pending and later operations of a connection that ended fail with this exception. A caller's own cancellation is
/// reported as <see cref="OperationCanceledException"/> instead.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
public class SshDisconnectedException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshDisconnectedException"/> class.
	/// </summary>
	public SshDisconnectedException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshDisconnectedException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshDisconnectedException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshDisconnectedException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshDisconnectedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the disconnect message that ended the connection.</summary>
	/// <value><see langword="null"/> when the stream ended without one.</value>
	public SshDisconnect? Disconnect { get; init; }
}
