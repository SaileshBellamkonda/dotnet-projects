// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// An attach to a held session. A refusal keeps the session.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshResumeMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets the held session.</summary>
	/// <value>What the session runs and where it is.</value>
	public required SshHeldSession Session { get; init; }
}
