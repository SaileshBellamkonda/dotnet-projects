// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// What a client starts.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshClientOperationKind
{
	/// <summary>Opening a channel.</summary>
	ChannelOpen = 0,

	/// <summary>Running a command.</summary>
	Command = 1,

	/// <summary>Starting a shell.</summary>
	Shell = 2,

	/// <summary>Starting a subsystem.</summary>
	Subsystem = 3,

	/// <summary>Asking for a forwarding.</summary>
	Forwarding = 4,
}
