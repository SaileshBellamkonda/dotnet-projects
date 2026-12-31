// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// The connect middleware of the client refused a connection.
/// </summary>
/// <remarks>
/// <para>
/// It is a type of its own so that a pool and a resumable session tell it apart and do not try again.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientMiddlewareRefusedException : SshException
{
	/// <summary>Initializes an exception with a default message.</summary>
	public SshClientMiddlewareRefusedException()
		: base("A middleware of the client refused the connection.")
	{
	}

	/// <summary>Initializes an exception with a message.</summary>
	/// <param name="message">What happened.</param>
	public SshClientMiddlewareRefusedException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes an exception with a message and a cause.</summary>
	/// <param name="message">What happened.</param>
	/// <param name="innerException">The cause.</param>
	public SshClientMiddlewareRefusedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the middleware that refused.</summary>
	/// <value>Its audit name; <see langword="null"/> when none is known.</value>
	public string? Middleware { get; init; }
}
