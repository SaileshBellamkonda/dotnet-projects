// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// A shell the client is about to start.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientShellMiddlewareContext : SshOperationMiddlewareContext
{
	/// <summary>Gets the pseudo-terminal asked for.</summary>
	/// <value><see langword="null"/> when none is.</value>
	public SshTerminalRequest? Terminal { get; init; }
}
