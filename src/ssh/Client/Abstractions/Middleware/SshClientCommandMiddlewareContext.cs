// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// A command the client is about to run.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientCommandMiddlewareContext : SshOperationMiddlewareContext
{
	/// <summary>Gets the command.</summary>
	/// <value>The command line as it is sent.</value>
	public required string Command { get; init; }

	/// <summary>Gets the pseudo-terminal asked for.</summary>
	/// <value><see langword="null"/> when none is.</value>
	public SshTerminalRequest? Terminal { get; init; }
}
