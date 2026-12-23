// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// What a check found about a client that connected to the broker.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshBrokerPeer
{
	/// <summary>Gets whether the client runs as the current user.</summary>
	/// <value><see langword="false"/> closes the client with nothing sent to it.</value>
	public required bool IsCurrentUser { get; init; }

	/// <summary>Gets the process id of the client, as the system gave it.</summary>
	/// <value>
	/// <see langword="null"/> when the system gave none. It is written to the audit and never decides who the client is,
	/// since another process can get the same id.
	/// </value>
	public int? ProcessId { get; init; }

	/// <summary>Gets the bytes the check read from the connection.</summary>
	/// <value>
	/// Empty by default. They are the start of the client's first message, and the broker reads on from them.
	/// </value>
	public ReadOnlyMemory<byte> BytesRead { get; init; }
}
