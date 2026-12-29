// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// A new server configuration could not be used, and the old one stays in force.
/// </summary>
/// <remarks>
/// <para>
/// The message holds the reason.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshServerReloadException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshServerReloadException"/> class.</summary>
	public SshServerReloadException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshServerReloadException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshServerReloadException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshServerReloadException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshServerReloadException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
