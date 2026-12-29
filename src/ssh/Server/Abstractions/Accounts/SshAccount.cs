// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>An operating system account, as it was found when its name was resolved.</summary>
/// <remarks>
/// <para>
/// A name is resolved once. What acts for the account afterwards uses <see cref="Id"/> and the identifiers of
/// <see cref="Groups"/>, never the name again.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public sealed class SshAccount
{
	/// <summary>Gets the name of the account.</summary>
	/// <value>As the system writes it, which can differ from what the client sent.</value>
	public required string Name { get; init; }

	/// <summary>Gets the identifier of the account.</summary>
	/// <value>The user id in decimal digits on Linux, the security identifier on Windows.</value>
	public required string Id { get; init; }

	/// <summary>Gets the home folder.</summary>
	/// <value>As the account database holds it; it need not exist.</value>
	public required string HomeDirectory { get; init; }

	/// <summary>Gets the program that runs the sessions of the account.</summary>
	/// <value>A path; empty where the system has no such setting.</value>
	public required string Shell { get; init; }

	/// <summary>Gets the groups of the account.</summary>
	/// <value>The primary group first.</value>
	public required IReadOnlyList<SshAccountGroup> Groups { get; init; }
}
