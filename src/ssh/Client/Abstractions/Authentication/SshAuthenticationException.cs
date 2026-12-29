// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// A client could not authenticate.
/// </summary>
/// <remarks>
/// <para>
/// Trying again with the same credentials does not help.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.1.
/// </para>
/// </remarks>
public sealed class SshAuthenticationException : SshException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshAuthenticationException"/> class.
	/// </summary>
	public SshAuthenticationException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshAuthenticationException"/> class with a message.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public SshAuthenticationException(string? message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshAuthenticationException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshAuthenticationException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the methods the server last said it can continue with.</summary>
	/// <value>Empty when the server gave none.</value>
	public IReadOnlyList<string> RemainingMethods { get; init; } = [];

	/// <summary>Gets a value that indicates whether a method had passed and the server needed more.</summary>
	/// <value><see langword="true"/> after a partial success.</value>
	public bool PartialSuccess { get; init; }
}
