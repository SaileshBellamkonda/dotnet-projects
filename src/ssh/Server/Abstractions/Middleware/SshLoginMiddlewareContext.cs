// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A login whose credentials and policies allow it, before an account session opens.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshLoginMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets the authentication methods that passed.</summary>
	/// <value>In the order they passed.</value>
	public required IReadOnlyList<string> Methods { get; init; }
}
