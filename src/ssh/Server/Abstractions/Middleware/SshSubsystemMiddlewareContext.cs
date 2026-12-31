// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A subsystem that is about to start, <c>sftp</c> included.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSubsystemMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets the name of the subsystem.</summary>
	/// <value>As the client asked for it.</value>
	public required string SubsystemName { get; init; }
}
