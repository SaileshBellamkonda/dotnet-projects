// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// What a password is asked for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public sealed class SshPasswordRequest
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required int Port { get; init; }

	/// <summary>Gets the user that authenticates.</summary>
	/// <value>The user name.</value>
	public required string UserName { get; init; }

	/// <summary>Gets what the server said when it asked for a new password.</summary>
	/// <value>
	/// Untrusted text with its control characters escaped; <see langword="null"/> when the current password is asked
	/// for.
	/// </value>
	public string? Prompt { get; init; }
}
