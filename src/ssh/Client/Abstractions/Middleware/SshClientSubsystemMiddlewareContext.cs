// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// A subsystem the client is about to start.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientSubsystemMiddlewareContext : SshOperationMiddlewareContext
{
	/// <summary>Gets the name of the subsystem.</summary>
	/// <value>As it is sent.</value>
	public required string SubsystemName { get; init; }
}
