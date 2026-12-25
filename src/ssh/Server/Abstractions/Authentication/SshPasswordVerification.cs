// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The outcome of a password check or change.
/// </summary>
/// <remarks>
/// <para>
/// A result that sets nothing rejects.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public sealed class SshPasswordVerification
{
	/// <summary>Gets the outcome.</summary>
	/// <value><see cref="SshPasswordStatus.Rejected"/> by default.</value>
	public SshPasswordStatus Status { get; init; }

	/// <summary>Gets what the client is told when a new password is asked for.</summary>
	/// <value>Text for people, or <see langword="null"/> for the built-in text.</value>
	public string? Prompt { get; init; }
}
