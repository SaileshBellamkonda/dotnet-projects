// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>A command that a fake server was asked to run.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshFakeCommand
{
	/// <summary>Gets the user.</summary>
	/// <value>The authenticated name.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the command.</summary>
	/// <value>As sent.</value>
	public required string Command { get; init; }

	/// <summary>Gets whether the script has an answer for it.</summary>
	/// <value><see langword="false"/> for a request the server refused.</value>
	public required bool Expected { get; init; }
}
