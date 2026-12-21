// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// What a recorder is told about a session when its recording starts.
/// </summary>
/// <remarks>
/// <para>
/// An instance is immutable and can be kept. The user name, command and terminal type come from a peer and are
/// untrusted: they are never used as part of a path as they are.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2 and 6.5.
/// </para>
/// </remarks>
public sealed class SshRecordingContext
{
	/// <summary>Gets the identifier of the connection.</summary>
	/// <value>The one the audit events of the connection carry.</value>
	public required string ConnectionId { get; init; }

	/// <summary>Gets the user.</summary>
	/// <value>The authenticated user name.</value>
	public string? UserName { get; init; }

	/// <summary>Gets the address of the peer.</summary>
	/// <value>That of the carrier.</value>
	public IPEndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the command.</summary>
	/// <value><see langword="null"/> for a shell.</value>
	public string? Command { get; init; }

	/// <summary>Gets the terminal type.</summary>
	/// <value>Such as <c>xterm-256color</c>; <see langword="null"/> without a terminal.</value>
	public string? TerminalType { get; init; }

	/// <summary>Gets the width of the terminal when the recording starts.</summary>
	/// <value>In characters; 0 without a terminal.</value>
	public uint Columns { get; init; }

	/// <summary>Gets the height of the terminal when the recording starts.</summary>
	/// <value>In characters; 0 without a terminal.</value>
	public uint Rows { get; init; }
}
