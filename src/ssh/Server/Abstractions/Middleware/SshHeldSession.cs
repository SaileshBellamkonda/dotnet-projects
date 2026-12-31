// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// The session a client asks to attach to.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshHeldSession
{
	/// <summary>Gets the connection the session is under or was under last.</summary>
	/// <value>The identifier of the logs and audit events of that connection.</value>
	public required string ConnectionId { get; init; }

	/// <summary>Gets the request that started the program.</summary>
	/// <value>Such as <c>shell</c>, <c>exec</c> or <c>subsystem</c>.</value>
	public required string RequestName { get; init; }

	/// <summary>Gets the command the session runs.</summary>
	/// <value><see langword="null"/> when it runs none. It is untrusted.</value>
	public string? Command { get; init; }
}
