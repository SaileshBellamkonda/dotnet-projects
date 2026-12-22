// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// An administration action was refused.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshAdministrationDeniedException : SshException
{
	/// <summary>Initializes a new instance of the <see cref="SshAdministrationDeniedException"/> class.</summary>
	public SshAdministrationDeniedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshAdministrationDeniedException"/> class.</summary>
	/// <param name="message">The message.</param>
	public SshAdministrationDeniedException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshAdministrationDeniedException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public SshAdministrationDeniedException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets who was refused.</summary>
	/// <value><see langword="null"/> when not known.</value>
	public SshAdminPrincipal? Principal { get; init; }

	/// <summary>Gets what was refused.</summary>
	/// <value>The action.</value>
	public SshAdministrationAction Action { get; init; }
}
