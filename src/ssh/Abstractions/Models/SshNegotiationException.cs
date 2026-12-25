// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The connection ended because the two sides share no algorithm in one category.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public class SshNegotiationException : SshDisconnectedException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshNegotiationException"/> class.
	/// </summary>
	public SshNegotiationException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshNegotiationException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshNegotiationException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshNegotiationException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshNegotiationException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the category that had no common entry.</summary>
	/// <value><see langword="null"/> when the category is not known.</value>
	public SshAlgorithmCategory? Category { get; init; }
}
