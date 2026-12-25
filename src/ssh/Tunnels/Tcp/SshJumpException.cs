// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// A connection through jump hosts failed at one server of the route.
/// </summary>
/// <remarks>
/// <para>
/// The inner exception says why. The connections to the servers before it are closed.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshJumpException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshJumpException"/> class.</summary>
	public SshJumpException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshJumpException"/> class with a message.</summary>
	/// <param name="message">What failed.</param>
	public SshJumpException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshJumpException"/> class with a message and a cause.</summary>
	/// <param name="message">What failed.</param>
	/// <param name="innerException">The cause.</param>
	public SshJumpException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the number of the server that failed.</summary>
	/// <value>1 for the first jump host; one more than the number of jump hosts for the target.</value>
	public int Hop { get; init; }

	/// <summary>Gets the host name of the server that failed.</summary>
	/// <value>As the route gives it.</value>
	public string HostName { get; init; } = string.Empty;

	/// <summary>Gets the port of the server that failed.</summary>
	/// <value>As the route gives it.</value>
	public int Port { get; init; }
}
